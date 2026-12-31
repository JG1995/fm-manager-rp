using System;
using System.Threading;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Adapter.Selection;

/// <summary>What draws the selector. Called on the game's main thread only.</summary>
internal interface IExistingPersonSelectorView
{
    void Render(SelectorSnapshot snapshot);

    void Close();
}

/// <summary>
/// Runs one selector: it feeds the user's input to the core session on the game's main thread,
/// fulfils what the session asks for (a search, a preview, a confirmation) on the background
/// worker, where a live read may wait across game ticks, and brings each answer back to the main
/// thread before the session and the view see it.
/// </summary>
internal sealed class ExistingPersonSelectorController
{
    // The session numbers its requests from 1, so 0 never is the latest request.
    private const int NoRequest = 0;

    private readonly PersonSelectorSession _session;
    private readonly IExistingPersonSelectorView _view;
    private readonly IPersonSearchPort _search;
    private readonly IPersonProfilePort _profiles;
    private readonly IBackgroundRunner _worker;
    private readonly IMainThreadDispatcher _dispatcher;
    private readonly Action<ExistingPersonSelectionResult> _onClosed;
    private int _latestRequestId = NoRequest;
    private (int RequestId, CancellationTokenSource Cancellation)? _runningSearch;
    private bool _closed;

    /// <param name="search">The search of this selector alone; it is disposed with the selector when it is disposable.</param>
    /// <param name="onClosed">Told once, on the main thread, what the user chose.</param>
    public ExistingPersonSelectorController(
        PersonSelectorSession session,
        IExistingPersonSelectorView view,
        IPersonSearchPort search,
        IPersonProfilePort profiles,
        IBackgroundRunner worker,
        IMainThreadDispatcher dispatcher,
        Action<ExistingPersonSelectionResult> onClosed)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _view = view ?? throw new ArgumentNullException(nameof(view));
        _search = search ?? throw new ArgumentNullException(nameof(search));
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _worker = worker ?? throw new ArgumentNullException(nameof(worker));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _onClosed = onClosed ?? throw new ArgumentNullException(nameof(onClosed));
    }

    /// <summary>Draws the selector's first state.</summary>
    public void Open() => Advance();

    public void SetSearchText(string? text) => Input(() => _session.SetSearchText(text));

    public void Execute(SelectorCommand command) => Input(() => _session.Execute(command));

    /// <summary>Previews the result row the user clicked.</summary>
    public void ChooseResult(int index) => Input(() => _session.ActivateResult(index));

    public void HandleKey(SelectorInputKey key, bool shift = false) => Execute(key switch
    {
        SelectorInputKey.Tab => shift ? SelectorCommand.FocusPrevious : SelectorCommand.FocusNext,
        SelectorInputKey.Enter or SelectorInputKey.Space => SelectorCommand.Activate,
        SelectorInputKey.Escape => SelectorCommand.Cancel,
        SelectorInputKey.UpArrow => SelectorCommand.SelectPreviousResult,
        SelectorInputKey.DownArrow => SelectorCommand.SelectNextResult,
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unsupported selector key."),
    });

    private void Input(Action applyToSession)
    {
        if (_closed)
        {
            return;
        }

        applyToSession();
        Advance();
    }

    /// <summary>Starts the read the session now waits for and shows the session's new state.</summary>
    private void Advance()
    {
        var request = _session.TakeRequest();
        if (_session.Outcome is { Closed: true } outcome)
        {
            Close(outcome);
            return;
        }

        var snapshot = _session.Snapshot;
        if (request is not null)
        {
            // The read is handed over before anything is drawn: a view that fails to draw must not
            // leave the session waiting for an answer nobody reads. A newer request also makes an
            // older one pointless: before the worker gets to it, and, for a search that already
            // waits for FM, while it runs.
            Volatile.Write(ref _latestRequestId, request.Id);
            var cancellation = ReplaceRunningSearch(request as SearchRequest);
            _worker.Run(() => Fulfil(request, cancellation));
        }
        else if (!snapshot.IsBusy)
        {
            // Nothing is waited for any more, so neither is a read the worker has not started or a
            // search it is in the middle of.
            Volatile.Write(ref _latestRequestId, NoRequest);
            ReplaceRunningSearch(next: null);
        }

        _view.Render(snapshot);
    }

    /// <summary>
    /// Tells the search that is running, if any, that nobody waits for it any more, and returns the
    /// token of the search that replaces it, or one that is never cancelled when none does.
    /// </summary>
    private CancellationToken ReplaceRunningSearch(SearchRequest? next)
    {
        if (_runningSearch is { } overtaken)
        {
            overtaken.Cancellation.Cancel();
            overtaken.Cancellation.Dispose();
        }

        _runningSearch = next is null ? null : (next.Id, new CancellationTokenSource());
        return _runningSearch?.Cancellation.Token ?? CancellationToken.None;
    }

    /// <summary>Lets go of a search that ran to its end: there is nothing left of it to cancel.</summary>
    private void ReleaseFinishedSearch(SelectorRequest request)
    {
        if (_runningSearch is { } finished && finished.RequestId == request.Id)
        {
            finished.Cancellation.Dispose();
            _runningSearch = null;
        }
    }

    private void Close(SelectorOutcome outcome)
    {
        _closed = true;
        Volatile.Write(ref _latestRequestId, NoRequest);
        ReplaceRunningSearch(next: null);
        try
        {
            _view.Close();
        }
        finally
        {
            // Whatever became of the view, the search is released and the owner learns the selector is gone.
            _worker.Run(() => (_search as IDisposable)?.Dispose());
            _onClosed(outcome.Confirmed && outcome.SelectedPerson is not null
                ? ExistingPersonSelectionResult.ConfirmedSelection(outcome.SelectedPerson)
                : ExistingPersonSelectionResult.Cancelled());
        }
    }

    /// <summary>Runs on the worker, where a live read may wait across game ticks.</summary>
    private void Fulfil(SelectorRequest request, CancellationToken cancellation)
    {
        if (Volatile.Read(ref _latestRequestId) != request.Id)
        {
            return;
        }

        Action<PersonSelectorSession> answer;
        try
        {
            answer = Read(request, cancellation);
        }
        catch (Exception exception)
        {
            answer = Failure(request, "The live read failed: " + GameFailure.Reason(exception));
        }

        if (cancellation.IsCancellationRequested)
        {
            // The search was overtaken while it ran; whatever it came back with answers nothing.
            return;
        }

        _dispatcher.Post(() =>
        {
            if (_closed)
            {
                return;
            }

            // The session ignores an answer to a request it no longer waits for.
            ReleaseFinishedSearch(request);
            answer(_session);
            Advance();
        });
    }

    private Action<PersonSelectorSession> Read(SelectorRequest request, CancellationToken cancellation)
    {
        switch (request)
        {
            case SearchRequest search:
                var found = _search.Search(search.Query, cancellation);
                return found.Succeeded
                    ? session => session.CompleteSearch(
                        search.Id,
                        PersonSearchQuery.Evaluate(found.Candidates, found.Truncated))
                    : Failure(request, found.Error ?? string.Empty);
            case PreviewRequest preview:
                var person = _profiles.ReadPerson(preview.Person.Identity.Uid, preview.Person.RecordHint);
                return person.Succeeded && person.Value is not null
                    ? session => session.CompletePreview(preview.Id, person.Value)
                    : Failure(request, person.Error ?? string.Empty);
            case ConfirmRequest confirm:
                var live = _profiles.ReadPerson(confirm.Previewed.Identity.Uid, confirm.Previewed.RecordHint);
                return live.Succeeded && live.Value is not null
                    ? session => session.CompleteConfirmation(confirm.Id, live.Value)
                    : Failure(
                        request,
                        LiveSelectionRevalidator.Revalidate(confirm.Previewed, null, live.Error).Error ?? string.Empty);
            default:
                throw new InvalidOperationException($"The selector asked for an unknown read: {request.GetType().Name}.");
        }
    }

    // An empty error leaves the wording to the session, which knows what failed.
    private static Action<PersonSelectorSession> Failure(SelectorRequest request, string error) =>
        request switch
        {
            SearchRequest => session => session.FailSearch(request.Id, error),
            PreviewRequest => session => session.FailPreview(request.Id, error),
            _ => session => session.RejectConfirmation(request.Id, error),
        };
}
