using System;
using System.Collections.Generic;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Adapter.Lifecycle;

/// <summary>
/// Turns what FM does, and a selection the user confirmed, into the core's identity operations.
/// FM's events and ticks arrive on the game's main thread; each operation runs on the worker,
/// where a live read may wait, one at a time, and its outcome is reported back on the main thread.
/// The core decides everything about the operation; this class decides only when to ask it.
/// </summary>
internal sealed class SelectionLifecycle
{
    private const string GaveUp =
        "FM did not report the new manager within 10 minutes. The existing-person operation stays pending "
        + "and is checked again when the career is loaded or continued.";

    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan CompletionPatience = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan UnreadablePatience = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ResumeQuiet = TimeSpan.FromSeconds(2);

    private readonly ExistingPersonIdentityCreation _creation;
    private readonly IBackgroundRunner _worker;
    private readonly IMainThreadDispatcher _dispatcher;
    private readonly Func<TimeSpan> _clock;
    private readonly Action<string> _report;
    private readonly Action _gameReplaced;
    private readonly Queue<(ExistingPersonSelectionResult Selection, Action<SelectionApplyOutcome> Then)> _applies = new();
    private bool _operating;
    private bool _addManagerSeen;
    private bool _abortSeen;
    private TimeSpan? _resumeDue;
    private Completion? _completion;
    private string? _lastTold;

    /// <param name="worker">The worker every identity operation runs on.</param>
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

            // Nothing was decided, so this is no failure of the operation and is not worded as one.
            IdentityCreationStatus.Unreadable =>
                "The new manager could not be checked yet: "
                + (string.IsNullOrWhiteSpace(outcome.Error) ? "FM could not be read" : outcome.Error.TrimEnd('.', ' '))
                + ". It is checked again when the career is loaded or continued.",

            // FM also adds and aborts managers this plugin has no part in.
            _ => null,
        };
    }

    /// <summary>Asks for the resume a start-up owes the journal.</summary>
    public void Start() => _resumeDue = _clock();

    /// <summary>
    /// Asks for a confirmed selection to be applied. It starts at the next tick at which no
    /// operation is running, and <paramref name="then"/> is told what became of it, on the main
    /// thread. Main thread only.
    /// </summary>
    public void Apply(ExistingPersonSelectionResult selection, Action<SelectionApplyOutcome> then)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(then);
        _applies.Enqueue((selection, then));
    }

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
        if (_applies.TryDequeue(out var apply))
        {
            // The user is waiting for this one, and it was asked for before whatever else waits
            // could start.
            Run(
                () => _creation.Apply(apply.Selection),
                exception => SelectionApplyOutcome.Failed("The selection could not be applied: " + GameFailure.Reason(exception)),
                apply.Then);
        }
        else if (_abortSeen)
        {
            _abortSeen = false;
            _completion = null;
            Run(_creation.CancelCreation, Tell);
        }
        else if (_addManagerSeen && _completion is null)
        {
            _addManagerSeen = false;
            Run(_creation.CompleteCreation, outcome => OnCompletionAttempt(outcome, since: now, unreadableSince: null));
        }
        else if (_completion is { } completion)
        {
            _addManagerSeen = false;
            if (now >= completion.NextAttempt)
            {
                Run(
                    _creation.CompleteCreation,
                    outcome => OnCompletionAttempt(outcome, completion.Since, completion.UnreadableSince));
            }
        }
        else if (_resumeDue <= now)
        {
            // Never while a completion is under way: a resume would abandon the operation FM is finishing.
            _resumeDue = null;
            Run(_creation.Resume, TellNews);
        }
    }

    /// <param name="since">When the completion began.</param>
    /// <param name="unreadableSince">Since when every attempt found FM unreadable; null when the last one was answered.</param>
    private void OnCompletionAttempt(IdentityCreationOutcome outcome, TimeSpan since, TimeSpan? unreadableSince)
    {
        if (outcome.Status != IdentityCreationStatus.None)
        {
            // The added manager is this plugin's, and the completion decides it. A resume asked for
            // meanwhile would decide from a career that is still being made, find no manager and
            // abandon the operation. The next load or continue asks again.
            _resumeDue = null;
        }

        var now = _clock();
        switch (outcome.Status)
        {
            case IdentityCreationStatus.AwaitingManager when now - since >= CompletionPatience:
                // The journal is untouched, so a later load or continue still decides the operation.
                _completion = null;
                Report(GaveUp);
                break;
            case IdentityCreationStatus.AwaitingManager:
                _completion = new Completion(since, now + RetryInterval, UnreadableSince: null);
                break;
            case IdentityCreationStatus.Unreadable when now - (unreadableSince ?? now) < UnreadablePatience:
                // The first attempts run while FM is busiest: a read it did not answer decides
                // nothing, so it is asked again like a manager that is not there yet.
                _completion = new Completion(since, now + RetryInterval, unreadableSince ?? now);
                break;
            default:
                _completion = null;
                Tell(outcome);
                break;
        }
    }

    /// <summary>
    /// Tells an outcome. That FM could not be read is told once, not at every attempt that finds
    /// the same: nothing changed in between.
    /// </summary>
    private void Tell(IdentityCreationOutcome outcome)
    {
        if (outcome.Status == IdentityCreationStatus.Unreadable)
        {
            TellNews(outcome);
        }
        else if (Describe(outcome) is { } words)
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

    private void Run(Func<IdentityCreationOutcome> operation, Action<IdentityCreationOutcome> then) =>
        Run(
            operation,
            exception => new IdentityCreationOutcome(IdentityCreationStatus.Failed, null, null, false, GameFailure.Reason(exception)),
            then);

    /// <summary>
    /// Runs one operation on the worker and hands its outcome to <paramref name="then"/> on the
    /// main thread. Until then no other operation starts.
    /// </summary>
    /// <param name="broken">The outcome of an operation that threw.</param>
    private void Run<TOutcome>(Func<TOutcome> operation, Func<Exception, TOutcome> broken, Action<TOutcome> then)
    {
        _operating = true;
        _worker.Run(() =>
        {
            TOutcome outcome;
            try
            {
                outcome = operation();
            }
            catch (Exception exception)
            {
                // An operation that broke is a failed one; the next one gets its turn all the same.
                outcome = broken(exception);
            }

            _dispatcher.Post(() =>
            {
                _operating = false;
                then(outcome);
            });
        });
    }

    /// <summary>A completion that waits for FM to say who the manager is.</summary>
    /// <param name="UnreadableSince">Since when every attempt found FM unreadable; null when the last one was answered.</param>
    private readonly record struct Completion(TimeSpan Since, TimeSpan NextAttempt, TimeSpan? UnreadableSince);
}
