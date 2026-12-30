using System;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.Operations;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Adapter.Creation;

/// <summary>
/// Applies a confirmed existing-person selection to manager creation, then completes,
/// cancels, or resumes the journaled identity operation using FM's manager-creation
/// actions and live identity readback.
/// </summary>
public sealed class ExistingPersonIdentityCreation
{
    private readonly ISelectionInterop _interop;
    private readonly SelectionContract _contract;
    private readonly OperationJournal _journal;
    private readonly IMainThreadDispatcher _dispatcher;
    private readonly OperationStateMachine _stateMachine;
    private readonly SelectionCompatibility _compatibility;
    private readonly PersonProfileReader _profileReader;
    private readonly ManagerCreationReader _creationReader;
    private readonly ManagerCreationWriter _creationWriter;
    private PersonRecord? _capturedOriginal;

    public ExistingPersonIdentityCreation(
        ISelectionInterop interop,
        SelectionContract contract,
        OperationJournal journal,
        IMainThreadDispatcher dispatcher,
        OperationStateMachine? stateMachine = null,
        SelectionCompatibility? compatibility = null)
    {
        _interop = interop ?? throw new ArgumentNullException(nameof(interop));
        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
        _journal = journal ?? throw new ArgumentNullException(nameof(journal));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _stateMachine = stateMachine ?? new OperationStateMachine();
        _compatibility = compatibility ?? SelectionCompatibility.CurrentRuntime;
        _profileReader = new PersonProfileReader(_interop, _contract);
        _creationReader = new ManagerCreationReader(_interop, _contract);
        _creationWriter = new ManagerCreationWriter(_interop, _contract);
    }

    public SelectionApplyOutcome Apply(ExistingPersonSelectionResult selection)
    {
        ArgumentNullException.ThrowIfNull(selection);

        if (!selection.Confirmed || selection.SelectedPerson is null)
        {
            return SelectionApplyOutcome.Rejected("No existing person was selected.");
        }

        var compatibilityError = _compatibility.Check(_contract);
        if (compatibilityError is not null)
        {
            return SelectionApplyOutcome.Rejected(compatibilityError);
        }

        var existingJournal = _journal.Read();
        if (existingJournal.Status == JournalReadStatus.Valid)
        {
            return SelectionApplyOutcome.Rejected("An existing-person identity operation is already pending.");
        }

        if (existingJournal.Status != JournalReadStatus.Missing)
        {
            return SelectionApplyOutcome.Failed(
                $"Safe continuation is unavailable: {existingJournal.Error}");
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

        _capturedOriginal = live;
        return SelectionApplyOutcome.Applied(persona, pending);
    }

    public IdentityCreationOutcome CompleteCreation()
    {
        var compatibilityError = _compatibility.Check(_contract);
        if (compatibilityError is not null)
        {
            return Failed(compatibilityError, null, null, true);
        }

        var journalRead = _journal.Read();
        if (journalRead.Status != JournalReadStatus.Valid || journalRead.Record is null)
        {
            return Failed(
                Combine(
                    "Safe continuation is unavailable.",
                    journalRead.Error ?? "No valid pending identity operation journal exists."),
                null,
                null,
                true);
        }

        var pending = journalRead.Record;
        if (pending.State != OperationState.IdentityPending)
        {
            return Failed(
                "Only a pending identity operation can complete manager creation.",
                pending,
                pending.NewManagerUid,
                IsOriginalUnchanged(pending.OriginalUid));
        }

        var committed = _dispatcher.Invoke(_creationWriter.CommitCreation);
        if (!committed.Succeeded)
        {
            var abandoned = AbandonPending(pending, out var cleanupError);
            var originalUnchanged = IsOriginalUnchanged(pending.OriginalUid);
            return Failed(
                Combine(committed.Error ?? "Manager creation was rejected by FM.", cleanupError),
                abandoned,
                null,
                originalUnchanged);
        }

        return VerifyCreatedManager(pending);
    }

    public IdentityCreationOutcome CancelCreation()
    {
        var journalRead = _journal.Read();
        if (journalRead.Status != JournalReadStatus.Valid || journalRead.Record is null)
        {
            return Failed(
                journalRead.Error ?? "No valid pending identity operation journal exists.",
                null,
                null,
                true);
        }

        var pending = journalRead.Record;
        if (pending.State != OperationState.IdentityPending)
        {
            return Failed(
                "Only a pending identity operation can be cancelled.",
                pending,
                pending.NewManagerUid,
                IsOriginalUnchanged(pending.OriginalUid));
        }

        var abandoned = AbandonPending(pending, out var cleanupError);
        var originalUnchanged = IsOriginalUnchanged(pending.OriginalUid);
        if (cleanupError is not null)
        {
            return Failed(cleanupError, abandoned, null, originalUnchanged);
        }

        return new IdentityCreationOutcome(
            IdentityCreationStatus.Cancelled,
            abandoned,
            null,
            originalUnchanged,
            null);
    }

    public IdentityCreationOutcome Resume()
    {
        var journalRead = _journal.Read();
        if (journalRead.Status == JournalReadStatus.Missing)
        {
            return IdentityCreationOutcome.None();
        }

        if (journalRead.Status != JournalReadStatus.Valid || journalRead.Record is null)
        {
            return Failed(
                Combine("Safe continuation is unavailable.", journalRead.Error ?? "The operation journal is invalid."),
                null,
                null,
                true);
        }

        var record = journalRead.Record;
        var compatibilityError = _compatibility.Check(_contract);
        if (compatibilityError is not null)
        {
            return Failed(compatibilityError, record, record.NewManagerUid, true);
        }

        return record.State switch
        {
            OperationState.IdentityPending => ResumePending(record),
            OperationState.IdentityVerified => ResumeVerified(record),
            OperationState.IdentityVerificationFailed => ResumeFailed(record),
            _ => Failed(
                $"The journaled operation state {record.State} is not an identity selection state.",
                record,
                record.NewManagerUid,
                IsOriginalUnchanged(record.OriginalUid)),
        };
    }

    private IdentityCreationOutcome ResumePending(OperationRecord pending)
    {
        var createdRead = _dispatcher.Invoke(_creationReader.ReadCreatedManagerUidIfPresent);
        if (!createdRead.Succeeded)
        {
            return PersistFailure(
                pending,
                createdRead.Error ?? "The created manager UID is unavailable or invalid.",
                null,
                IsOriginalUnchanged(pending.OriginalUid));
        }

        if (!createdRead.Value.HasValue)
        {
            var abandoned = AbandonPending(pending, out var cleanupError);
            var originalUnchanged = IsOriginalUnchanged(pending.OriginalUid);
            if (cleanupError is not null)
            {
                return Failed(cleanupError, abandoned, null, originalUnchanged);
            }

            return new IdentityCreationOutcome(
                IdentityCreationStatus.Abandoned,
                abandoned,
                null,
                originalUnchanged,
                null);
        }

        var managerUid = createdRead.Value.Value;
        if (managerUid == pending.OriginalUid)
        {
            return PersistFailure(
                pending,
                "The created manager UID equals the original person UID.",
                null,
                IsOriginalUnchanged(pending.OriginalUid));
        }

        return VerifyManagerIdentity(pending, managerUid);
    }

    private IdentityCreationOutcome ResumeVerified(OperationRecord record)
    {
        if (!record.NewManagerUid.HasValue)
        {
            return Failed(
                "The verified identity journal is missing the manager UID.",
                record,
                null,
                true);
        }

        var managerUid = record.NewManagerUid.Value;
        var originalRead = _dispatcher.Invoke(() => _profileReader.Read(record.OriginalUid));
        if (!originalRead.Succeeded || originalRead.Value is null)
        {
            return InvalidateIdentity(
                record,
                originalRead.Error ?? "The original person is unavailable.",
                managerUid,
                false);
        }

        var originalUnchanged = IsOriginalUnchanged(record.OriginalUid);
        if (_capturedOriginal is not null
            && _capturedOriginal.Identity.Uid == record.OriginalUid
            && !originalUnchanged)
        {
            return InvalidateIdentity(
                record,
                "The original person changed after identity verification.",
                managerUid,
                false);
        }

        var createdRead = _dispatcher.Invoke(_creationReader.ReadCreatedManagerUidIfPresent);
        if (!createdRead.Succeeded || !createdRead.Value.HasValue)
        {
            return InvalidateIdentity(
                record,
                createdRead.Error ?? "The live manager UID is unavailable.",
                managerUid,
                originalUnchanged);
        }

        if (createdRead.Value.Value != managerUid)
        {
            return InvalidateIdentity(
                record,
                "The live manager UID does not match the journaled manager UID.",
                managerUid,
                originalUnchanged);
        }

        var personaRead = _dispatcher.Invoke(_creationReader.ReadPersona);
        if (!personaRead.Succeeded || personaRead.Value is null)
        {
            return InvalidateIdentity(
                record,
                personaRead.Error ?? "The manager persona is unavailable.",
                managerUid,
                originalUnchanged);
        }

        var snapshot = personaRead.Value;
        var verification = IdentityVerifier.VerifyManager(
            originalRead.Value.Identity,
            managerUid,
            new ManagerPersona(snapshot.FirstName, snapshot.SecondName));
        if (!verification.Matches)
        {
            return InvalidateIdentity(
                record,
                verification.Error ?? "The new manager identity does not match the selected person.",
                managerUid,
                originalUnchanged);
        }

        return new IdentityCreationOutcome(
            IdentityCreationStatus.Verified,
            record,
            managerUid,
            originalUnchanged,
            null);
    }

    private IdentityCreationOutcome ResumeFailed(OperationRecord record)
    {
        return Failed(
            record.Outcome ?? "Manager identity verification failed.",
            record,
            record.NewManagerUid,
            IsOriginalUnchanged(record.OriginalUid));
    }

    private IdentityCreationOutcome VerifyCreatedManager(OperationRecord pending)
    {
        var managerUidRead = _dispatcher.Invoke(
            () => _creationReader.ReadNewManagerUid(pending.OriginalUid));
        if (!managerUidRead.Succeeded)
        {
            return PersistFailure(
                pending,
                managerUidRead.Error ?? "The created manager UID is unavailable.",
                null,
                IsOriginalUnchanged(pending.OriginalUid));
        }

        return VerifyManagerIdentity(pending, managerUidRead.Value);
    }

    private IdentityCreationOutcome VerifyManagerIdentity(OperationRecord pending, int managerUid)
    {
        var originalRead = _dispatcher.Invoke(() => _profileReader.Read(pending.OriginalUid));
        if (!originalRead.Succeeded || originalRead.Value is null)
        {
            return PersistFailure(
                pending,
                originalRead.Error ?? "The original person is unavailable.",
                managerUid,
                false);
        }

        var originalUnchanged = IsOriginalUnchanged(pending.OriginalUid);
        if (_capturedOriginal is not null
            && _capturedOriginal.Identity.Uid == pending.OriginalUid
            && !originalUnchanged)
        {
            return PersistFailure(
                pending,
                "The original person changed during manager creation.",
                managerUid,
                false);
        }

        var personaRead = _dispatcher.Invoke(_creationReader.ReadPersona);
        if (!personaRead.Succeeded || personaRead.Value is null)
        {
            return PersistFailure(
                pending,
                personaRead.Error ?? "The manager persona is unavailable.",
                managerUid,
                originalUnchanged);
        }

        var snapshot = personaRead.Value;
        var transition = _stateMachine.VerifyIdentity(
            pending,
            originalRead.Value.Identity,
            managerUid,
            new ManagerPersona(snapshot.FirstName, snapshot.SecondName));
        if (!transition.Succeeded)
        {
            return Failed(transition.Error!, pending, managerUid, originalUnchanged);
        }

        return PersistOutcome(transition.Record!, managerUid, originalUnchanged);
    }

    private IdentityCreationOutcome PersistFailure(
        OperationRecord pending,
        string error,
        int? managerUid,
        bool originalUnchanged)
    {
        var transition = _stateMachine.FailIdentity(pending, error, managerUid);
        if (!transition.Succeeded)
        {
            return Failed(error, pending, managerUid, originalUnchanged);
        }

        return PersistOutcome(transition.Record!, managerUid, originalUnchanged);
    }

    private IdentityCreationOutcome InvalidateIdentity(
        OperationRecord record,
        string error,
        int? managerUid,
        bool originalUnchanged)
    {
        var transition = _stateMachine.InvalidateIdentity(record, error);
        if (!transition.Succeeded)
        {
            return Failed(error, record, managerUid, originalUnchanged);
        }

        var write = _journal.Write(transition.Record!);
        if (!write.Succeeded)
        {
            return Failed(
                $"The operation outcome could not be recorded: {write.Error}",
                transition.Record,
                managerUid,
                originalUnchanged);
        }

        return Failed(
            transition.Record!.Outcome ?? error,
            transition.Record,
            managerUid,
            originalUnchanged);
    }

    private IdentityCreationOutcome PersistOutcome(
        OperationRecord record,
        int? managerUid,
        bool originalUnchanged)
    {
        var write = _journal.Write(record);
        if (!write.Succeeded)
        {
            return Failed(
                $"The operation outcome could not be recorded: {write.Error}",
                record,
                managerUid,
                originalUnchanged);
        }

        return record.State == OperationState.IdentityVerified
            ? new IdentityCreationOutcome(
                IdentityCreationStatus.Verified,
                record,
                managerUid,
                originalUnchanged,
                null)
            : Failed(
                record.Outcome ?? "Manager identity verification failed.",
                record,
                managerUid,
                originalUnchanged);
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

    private bool IsOriginalUnchanged(int originalUid)
    {
        var read = _dispatcher.Invoke(() => _profileReader.Read(originalUid));
        if (!read.Succeeded || read.Value is null)
        {
            return false;
        }

        return _capturedOriginal is null
            || _capturedOriginal.Identity.Uid != originalUid
            || PersonRecordComparer.AreEquivalent(_capturedOriginal, read.Value);
    }

    private static IdentityCreationOutcome Failed(
        string error,
        OperationRecord? record,
        int? managerUid,
        bool originalUnchanged) =>
        new(IdentityCreationStatus.Failed, record, managerUid, originalUnchanged, error);

    private static string Combine(string? first, string? second)
    {
        if (string.IsNullOrWhiteSpace(first))
        {
            return second ?? "The operation failed.";
        }

        return string.IsNullOrWhiteSpace(second) ? first : $"{first} {second}";
    }
}
