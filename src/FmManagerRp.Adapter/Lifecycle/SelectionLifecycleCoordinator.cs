using System;
using FmManagerRp.Adapter.Creation;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.Operations;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Adapter.Lifecycle;

/// <summary>
/// Wires selector results and FM's manager-creation lifecycle to the core identity-creation
/// service. Every live operation stays on the main-thread dispatcher, and each outcome is
/// reported to the visible status sink instead of failing silently.
/// </summary>
public sealed class SelectionLifecycleCoordinator
{
    private readonly ExistingPersonIdentityCreation _creation;
    private readonly OperationJournal _journal;
    private readonly IMainThreadDispatcher _dispatcher;
    private readonly ISelectionLifecycleSignals _signals;
    private readonly Action<string> _report;

    public SelectionLifecycleCoordinator(
        ExistingPersonIdentityCreation creation,
        OperationJournal journal,
        IMainThreadDispatcher dispatcher,
        Action<string>? report = null,
        ISelectionLifecycleSignals? signals = null)
    {
        _creation = creation ?? throw new ArgumentNullException(nameof(creation));
        _journal = journal ?? throw new ArgumentNullException(nameof(journal));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _signals = signals ?? NullSelectionLifecycleSignals.Instance;
        _report = report ?? (_ => { });
    }

    public string LastStatus { get; private set; } = string.Empty;

    public bool HasPendingIdentity => ReadJournal() == OperationState.IdentityPending;

    public void BeginManagerCreationLifecycle()
    {
        _signals.InvalidateLiveReads();
        _signals.ResetCommitObservation();
    }

    public bool HasObservedCommit() => _signals.HasObservedCommit();

    public void ResetCommitObservation() => _signals.ResetCommitObservation();

    public void InvalidateLiveReads() => _signals.InvalidateLiveReads();

    public SelectionApplyOutcome Apply(ExistingPersonSelectionResult selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        BeginManagerCreationLifecycle();
        SelectionApplyOutcome outcome;
        try
        {
            outcome = _dispatcher.Invoke(() => _creation.Apply(selection));
        }
        catch (Exception exception)
        {
            outcome = SelectionApplyOutcome.Failed($"Selection could not be applied: {exception.Message}");
        }

        if (outcome.Status == SelectionApplyStatus.Applied && outcome.Persona is not null)
        {
            Report($"Existing person applied: {outcome.Persona.FirstName} {outcome.Persona.SecondName}. Review the ordinary manager fields and confirm normally.");
        }
        else
        {
            Report(DescribeApply(outcome));
        }

        return outcome;
    }

    public IdentityCreationOutcome Complete()
    {
        InvalidateLiveReads();
        IdentityCreationOutcome outcome;
        try
        {
            outcome = _dispatcher.Invoke(_creation.CompleteCreation);
        }
        catch (Exception exception)
        {
            outcome = Failed("Manager identity verification could not be completed: " + exception.Message);
        }
        finally
        {
            ResetCommitObservation();
        }

        Report(DescribeIdentity(outcome));
        return outcome;
    }

    public IdentityCreationOutcome Cancel()
    {
        BeginManagerCreationLifecycle();
        IdentityCreationOutcome outcome;
        try
        {
            outcome = _dispatcher.Invoke(_creation.CancelCreation);
        }
        catch (Exception exception)
        {
            outcome = Failed("Manager creation cancellation could not be completed: " + exception.Message);
        }

        Report(DescribeIdentity(outcome));
        return outcome;
    }

    public IdentityCreationOutcome Resume()
    {
        InvalidateLiveReads();
        IdentityCreationOutcome outcome;
        try
        {
            outcome = _dispatcher.Invoke(_creation.Resume);
        }
        catch (Exception exception)
        {
            outcome = Failed("Pending identity operation recovery failed: " + exception.Message);
        }

        if (outcome.Status != IdentityCreationStatus.None)
        {
            Report(DescribeIdentity(outcome));
        }

        return outcome;
    }

    public void Report(string message)
    {
        LastStatus = message ?? string.Empty;
        _report(LastStatus);
    }

    private OperationState? ReadJournal()
    {
        var read = _journal.Read();
        return read.Status == JournalReadStatus.Valid && read.Record is not null
            ? read.Record.State
            : null;
    }

    private static IdentityCreationOutcome Failed(string error) =>
        new(IdentityCreationStatus.Failed, null, null, true, error);

    private static string DescribeApply(SelectionApplyOutcome outcome)
    {
        if (outcome.Status == SelectionApplyStatus.Applied)
        {
            return "Existing person applied.";
        }

        var error = outcome.Error ?? "The selected person could not be applied.";
        return "Selection failed: " + error;
    }

    private sealed class NullSelectionLifecycleSignals : ISelectionLifecycleSignals
    {
        public static NullSelectionLifecycleSignals Instance { get; } = new();

        public void InvalidateLiveReads()
        {
        }

        public bool HasObservedCommit() => false;

        public void ResetCommitObservation()
        {
        }
    }

    private static string DescribeIdentity(IdentityCreationOutcome outcome)
    {
        if (outcome.Status == IdentityCreationStatus.Verified && outcome.ManagerUid.HasValue)
        {
            return $"Manager identity verified with UID {outcome.ManagerUid.Value}; the original person is unchanged and the operation is ready for history transfer.";
        }

        if (outcome.Status == IdentityCreationStatus.Failed)
        {
            var detail = outcome.Error ?? "Manager identity verification failed.";
            return "Identity creation failed: " + detail;
        }

        if (outcome.Status is IdentityCreationStatus.Cancelled or IdentityCreationStatus.Abandoned)
        {
            return "Manager creation was cancelled; the original person is unchanged.";
        }

        if (outcome.Status == IdentityCreationStatus.None)
        {
            return "No pending identity operation exists.";
        }

        return "Identity operation state: " + outcome.Status + ".";
    }
}
