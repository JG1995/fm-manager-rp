using System;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Creation;

namespace FmManagerRp.Adapter.Lifecycle;

/// <summary>
/// Turns what FM does into the core's identity operations. FM's events and ticks arrive on the
/// game's main thread; each operation runs on the worker, where a live read may wait, one at a
/// time, and its outcome is reported back on the main thread. The core decides everything about
/// the operation; this class decides only when to ask it.
/// </summary>
internal sealed class SelectionLifecycle
{
    private const string GaveUp =
        "FM did not report the new manager within 10 minutes. The existing-person operation stays pending "
        + "and is checked again when the career is loaded or continued.";

    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan CompletionPatience = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ResumeQuiet = TimeSpan.FromSeconds(2);

    private readonly ExistingPersonIdentityCreation _creation;
    private readonly IBackgroundRunner _worker;
    private readonly IMainThreadDispatcher _dispatcher;
    private readonly Func<TimeSpan> _clock;
    private readonly Action<string> _report;
    private readonly Action _gameReplaced;
    private bool _operating;
    private bool _addManagerSeen;
    private bool _abortSeen;
    private TimeSpan? _resumeDue;
    private Completion? _completion;
    private string? _lastTold;

    /// <param name="worker">The worker every identity operation runs on, shared with the apply of a selection.</param>
    /// <param name="report">Told each outcome worth telling, on the main thread.</param>
    /// <param name="gameReplaced">
    /// Called when FM creates or loads a game, so what was read of the last one can be forgotten.
    /// It runs inside FM's own send and must only take note.
    /// </param>
    public SelectionLifecycle(
        ExistingPersonIdentityCreation creation,
        IBackgroundRunner worker,
        IMainThreadDispatcher dispatcher,
        Func<TimeSpan> clock,
        Action<string> report,
        Action gameReplaced)
    {
        _creation = creation ?? throw new ArgumentNullException(nameof(creation));
        _worker = worker ?? throw new ArgumentNullException(nameof(worker));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _report = report ?? throw new ArgumentNullException(nameof(report));
        _gameReplaced = gameReplaced ?? throw new ArgumentNullException(nameof(gameReplaced));
    }

    /// <summary>The words for an outcome, or null when there is nothing to tell.</summary>
    public static string? Describe(IdentityCreationOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return outcome.Status switch
        {
            // The core says "unchanged" only when a live read in this session supports it.
            IdentityCreationStatus.Verified => outcome.OriginalUnchanged
                ? "Manager identity verified. The original person is unchanged and the operation is ready for history transfer."
                : "Manager identity verified. The operation is ready for history transfer.",
            IdentityCreationStatus.Failed => "Identity creation failed: " + (outcome.Error ?? "no reason was given."),
            IdentityCreationStatus.Cancelled => outcome.OriginalUnchanged
                ? "Manager creation was cancelled; the original person is unchanged."
                : "Manager creation was cancelled; no existing-person operation is pending.",

            // Nothing was cancelled just now: FM closed before it created the manager, or the
            // manager it has was created without the selection.
            IdentityCreationStatus.Abandoned => outcome.OriginalUnchanged
                ? "The existing-person selection was not used for a manager and is no longer pending; the original person is unchanged."
                : "An earlier existing-person selection was not used for a manager and is no longer pending.",

            // FM also adds and aborts managers this plugin has no part in.
            _ => null,
        };
    }

    /// <summary>Asks for the resume a start-up owes the journal.</summary>
    public void Start() => _resumeDue = _clock();

    /// <summary>Notes an event FM's UI sent. Called inside FM's own send, so it only takes note.</summary>
    public void OnEvent(uint eventId)
    {
        if (eventId is SelectionContract.Events.CreateGame
            or SelectionContract.Events.LoadGame
            or SelectionContract.Events.LoadedSaveGame)
        {
            // Another game is created or loaded, so what was read of the last one is stale.
            _gameReplaced();
        }

        switch (eventId)
        {
            case SelectionContract.Events.AddManager:
                _addManagerSeen = true;
                break;
            case SelectionContract.Events.AbortAddManager:
                _abortSeen = true;
                break;
            case SelectionContract.Events.LoadGame:
                // A load starts and is still running: a resume now would read half a career and
                // could abandon an operation on its "no manager". The events that end the load ask for it.
                _resumeDue = null;
                break;
            case SelectionContract.Events.LoadedSaveGame:
            case SelectionContract.Events.ContinueGame:
                // A load sends several of these in a row; the resume waits until they went quiet.
                _resumeDue = _clock() + ResumeQuiet;
                break;
        }
    }

    /// <summary>Called every game tick: starts the next operation once the one before has ended.</summary>
    public void Tick()
    {
        if (_operating)
        {
            return;
        }

        var now = _clock();
        if (_abortSeen)
        {
            _abortSeen = false;
            _completion = null;
            Run(_creation.CancelCreation, Tell);
        }
        else if (_addManagerSeen && _completion is null)
        {
            _addManagerSeen = false;
            Run(_creation.CompleteCreation, outcome => OnCompletionAttempt(outcome, since: now));
        }
        else if (_completion is { } completion)
        {
            _addManagerSeen = false;
            if (now >= completion.NextAttempt)
            {
                Run(_creation.CompleteCreation, outcome => OnCompletionAttempt(outcome, completion.Since));
            }
        }
        else if (_resumeDue <= now)
        {
            // Never while a completion is under way: a resume would abandon the operation FM is finishing.
            _resumeDue = null;
            Run(_creation.Resume, TellNews);
        }
    }

    private void OnCompletionAttempt(IdentityCreationOutcome outcome, TimeSpan since)
    {
        if (outcome.Status != IdentityCreationStatus.None)
        {
            // The added manager is this plugin's, and the completion decides it. A resume asked for
            // meanwhile would decide from a career that is still being made, find no manager and
            // abandon the operation. The next load or continue asks again.
            _resumeDue = null;
        }

        if (outcome.Status != IdentityCreationStatus.AwaitingManager)
        {
            _completion = null;
            Tell(outcome);
            return;
        }

        var now = _clock();
        if (now - since >= CompletionPatience)
        {
            // The journal is untouched, so a later load or continue still decides the operation.
            _completion = null;
            Report(GaveUp);
            return;
        }

        _completion = new Completion(since, now + RetryInterval);
    }

    private void Tell(IdentityCreationOutcome outcome)
    {
        if (Describe(outcome) is { } words)
        {
            Report(words);
        }
    }

    /// <summary>
    /// Tells what a resume found unless it is what was told last: a career is loaded and continued
    /// many times, and each time the resume finds the same journaled operation.
    /// </summary>
    private void TellNews(IdentityCreationOutcome outcome)
    {
        if (Describe(outcome) is { } words && words != _lastTold)
        {
            Report(words);
        }
    }

    private void Report(string words)
    {
        _lastTold = words;
        _report(words);
    }

    private void Run(Func<IdentityCreationOutcome> operation, Action<IdentityCreationOutcome> then)
    {
        _operating = true;
        _worker.Run(() =>
        {
            IdentityCreationOutcome outcome;
            try
            {
                outcome = operation();
            }
            catch (Exception exception)
            {
                // An operation that broke is a failed one; the next event gets its turn all the same.
                outcome = new IdentityCreationOutcome(IdentityCreationStatus.Failed, null, null, false, GameFailure.Reason(exception));
            }

            _dispatcher.Post(() =>
            {
                _operating = false;
                then(outcome);
            });
        });
    }

    /// <summary>A completion that waits for FM to say who the manager is.</summary>
    private readonly record struct Completion(TimeSpan Since, TimeSpan NextAttempt);
}
