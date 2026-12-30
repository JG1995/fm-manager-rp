using System;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.Operations;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Adapter.Creation;

public enum SelectionApplyStatus
{
    Applied = 1,
    Rejected = 2,
    Failed = 3,
}

public sealed record SelectionApplyOutcome(
    SelectionApplyStatus Status,
    ManagerPersona? Persona,
    OperationRecord? Operation,
    string? Error)
{
    public bool Succeeded => Status == SelectionApplyStatus.Applied;

    public static SelectionApplyOutcome Applied(ManagerPersona persona, OperationRecord operation) =>
        new(SelectionApplyStatus.Applied, persona, operation, null);

    public static SelectionApplyOutcome Rejected(string error) =>
        new(SelectionApplyStatus.Rejected, null, null, error);

    public static SelectionApplyOutcome Failed(
        string error,
        ManagerPersona? persona = null,
        OperationRecord? operation = null) =>
        new(SelectionApplyStatus.Failed, persona, operation, error);
}

/// <summary>
/// Applies a confirmed existing-person selection to manager creation. It writes only the
/// supported persona fields, leaves FM's controls editable and validation untouched, and
/// journals the original before manager creation can be finalized.
/// </summary>
public sealed class ExistingPersonIdentityCreation
{
    private readonly ISelectionInterop _interop;
    private readonly SelectionContract _contract;
    private readonly OperationJournal _journal;
    private readonly IMainThreadDispatcher _dispatcher;
    private readonly OperationStateMachine _stateMachine;
    private readonly PersonProfileReader _profileReader;
    private readonly ManagerCreationWriter _creationWriter;

    public ExistingPersonIdentityCreation(
        ISelectionInterop interop,
        SelectionContract contract,
        OperationJournal journal,
        IMainThreadDispatcher dispatcher,
        OperationStateMachine? stateMachine = null)
    {
        _interop = interop ?? throw new ArgumentNullException(nameof(interop));
        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
        _journal = journal ?? throw new ArgumentNullException(nameof(journal));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _stateMachine = stateMachine ?? new OperationStateMachine();
        _profileReader = new PersonProfileReader(_interop, _contract);
        _creationWriter = new ManagerCreationWriter(_interop, _contract);
    }

    public SelectionApplyOutcome Apply(ExistingPersonSelectionResult selection)
    {
        ArgumentNullException.ThrowIfNull(selection);

        if (!selection.Confirmed || selection.SelectedPerson is null)
        {
            return SelectionApplyOutcome.Rejected("No existing person was selected.");
        }

        var contractError = ContractVersionError();
        if (contractError is not null)
        {
            return SelectionApplyOutcome.Rejected(contractError);
        }

        var selected = selection.SelectedPerson;
        var liveRead = _dispatcher.Invoke(() => _profileReader.Read(selected.Identity.Uid));
        if (!liveRead.Succeeded || liveRead.Value is null)
        {
            return SelectionApplyOutcome.Rejected(
                $"The selected person no longer resolves in the live new-career source: {liveRead.Error}");
        }

        var live = liveRead.Value;
        var eligibility = PersonEligibility.Evaluate(live);
        if (!eligibility.IsEligible)
        {
            return SelectionApplyOutcome.Rejected(
                eligibility.Reason ?? "The selected person is not eligible.");
        }

        if (!PersonRecordComparer.AreSameIdentityAndHistory(selected, live))
        {
            return SelectionApplyOutcome.Rejected(
                "The selected person changed in the live new-career source. Review the selection again.");
        }

        var persona = ManagerPersona.FromPerson(live);
        var started = _stateMachine.StartIdentityOperation(_contract.GameBuild, live.Identity.Uid);
        if (!started.Succeeded)
        {
            return SelectionApplyOutcome.Rejected(started.Error!);
        }

        var pending = started.Record!;
        var journalWrite = _journal.Write(pending);
        if (!journalWrite.Succeeded)
        {
            return SelectionApplyOutcome.Failed($"Safe continuation is unavailable: {journalWrite.Error}");
        }

        var applied = _dispatcher.Invoke(() => _creationWriter.ApplyPersona(persona));
        if (!applied.Succeeded)
        {
            var abandoned = AbandonPending(pending, out var cleanupError);
            return SelectionApplyOutcome.Failed(
                Combine(applied.Error!, cleanupError),
                persona,
                abandoned);
        }

        return SelectionApplyOutcome.Applied(persona, pending);
    }

    private OperationRecord? AbandonPending(OperationRecord pending, out string? error)
    {
        error = null;
        var abandoned = _stateMachine.AbandonUncreated(pending);
        var record = abandoned.Succeeded ? abandoned.Record : pending;
        if (!abandoned.Succeeded)
        {
            error = abandoned.Error;
        }

        var cleared = _journal.Clear();
        if (!cleared.Succeeded)
        {
            error = Combine(error, cleared.Error);
        }

        return record;
    }

    private string? ContractVersionError() =>
        _contract.Version != SelectionContractCatalog.CurrentVersion
            ? $"Unsupported selection contract version {_contract.Version}."
            : null;

    private static string Combine(string? first, string? second)
    {
        if (string.IsNullOrWhiteSpace(first))
        {
            return second ?? "The operation failed.";
        }

        return string.IsNullOrWhiteSpace(second) ? first : $"{first} {second}";
    }
}
