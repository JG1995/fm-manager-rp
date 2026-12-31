using System;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.Operations;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Core.Creation;

/// <summary>
/// Applies a confirmed existing-person selection to manager creation, then completes,
/// cancels, or resumes the journaled identity operation using FM's manager-creation
/// actions and live identity readback.
/// </summary>
public sealed class ExistingPersonIdentityCreation
{
    private readonly IPersonProfilePort _profiles;
    private readonly IManagerCreationPort _managerCreation;
    private readonly IMainThreadDispatchPort _dispatcher;
    private readonly OperationJournal _journal;
    private readonly OperationStateMachine _stateMachine;
    private readonly ICompatibilityGuard _compatibility;
    private PersonRecord? _capturedOriginal;

    public ExistingPersonIdentityCreation(
        IPersonProfilePort profiles,
        IManagerCreationPort managerCreation,
        IMainThreadDispatchPort dispatcher,
        OperationJournal journal,
        OperationStateMachine? stateMachine = null,
        ICompatibilityGuard? compatibility = null)
    {
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _managerCreation = managerCreation ?? throw new ArgumentNullException(nameof(managerCreation));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _journal = journal ?? throw new ArgumentNullException(nameof(journal));
        _stateMachine = stateMachine ?? new OperationStateMachine();
        _compatibility = compatibility ?? new UnsupportedCompatibilityGuard();
    }

    public SelectionApplyOutcome Apply(ExistingPersonSelectionResult selection)
    {
        ArgumentNullException.ThrowIfNull(selection);

        if (!selection.Confirmed || selection.SelectedPerson is null)
        {
            return SelectionApplyOutcome.Rejected("No existing person was selected.");
        }

        var selected = selection.SelectedPerson;
        if (selected.Identity is null || selected.Identity.Uid <= 0)
        {
            return SelectionApplyOutcome.Rejected("The selected person identity is missing or its UID is not positive.");
        }

        var compatibilityError = _compatibility.Check();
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

        var liveRead = _dispatcher.Invoke(() => _profiles.ReadPerson(selected.Identity.Uid));
        var validation = LiveSelectionRevalidator.Revalidate(
            selected,
            liveRead.Succeeded ? liveRead.Value : null,
            liveRead.Error);
        if (!validation.Succeeded || validation.Person is null)
        {
            return SelectionApplyOutcome.Rejected(validation.Error!);
        }

        var live = validation.Person;
        var persona = ManagerPersona.FromPerson(live);
        var started = _stateMachine.StartIdentityOperation(_compatibility.GameBuild, live.Identity.Uid, null);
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

        var applied = _dispatcher.Invoke(() => _managerCreation.WritePersona(persona));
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
        var compatibilityError = _compatibility.Check();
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

        var createdRead = ReadCreatedManagerUid();
        if (createdRead.Status != CreatedManagerUidReadStatus.Missing)
        {
            return VerifyExistingCreatedManager(pending, createdRead);
        }

        var committed = _dispatcher.Invoke(_managerCreation.CommitCreation);
        switch (committed.Status)
        {
            case ManagerCommitStatus.Rejected:
                var abandoned = AbandonPending(pending, out var cleanupError);
                return Failed(Combine(committed.Error ?? "Manager creation was rejected by FM.", cleanupError),
                    abandoned, null, IsOriginalUnchanged(pending.OriginalUid));
            case ManagerCommitStatus.Unconfirmed:
                return Failed(committed.Error ?? "FM did not confirm manager creation after the creation event.",
                    pending, null, IsOriginalUnchanged(pending.OriginalUid));
            default:
                return VerifyCreatedManager(pending);
        }
    }

    public IdentityCreationOutcome CancelCreation()
    {
        var compatibilityError = _compatibility.Check();
        if (compatibilityError is not null)
        {
            return Failed(compatibilityError, null, null, true);
        }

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

        return ResolvePendingCreation(pending, cancelWhenUncreated: true);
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
        var compatibilityError = _compatibility.Check();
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

    private IdentityCreationOutcome ResumePending(OperationRecord pending) =>
        ResolvePendingCreation(pending, cancelWhenUncreated: false);

    private IdentityCreationOutcome ResolvePendingCreation(
        OperationRecord pending,
        bool cancelWhenUncreated)
    {
        var createdRead = ReadCreatedManagerUid();
        if (createdRead.Status == CreatedManagerUidReadStatus.Missing)
        {
            return AbandonToOutcome(pending, cancelWhenUncreated ? IdentityCreationStatus.Cancelled : IdentityCreationStatus.Abandoned);
        }

        return VerifyExistingCreatedManager(pending, createdRead);
    }

    private IdentityCreationOutcome VerifyExistingCreatedManager(
        OperationRecord pending,
        CreatedManagerUidReadResult createdRead)
    {
        if (createdRead.Status != CreatedManagerUidReadStatus.Read || !createdRead.Uid.HasValue)
        {
            return Failed(createdRead.Error ?? "The created manager UID is unreadable.", pending, null, IsOriginalUnchanged(pending.OriginalUid));
        }

        var managerUid = createdRead.Uid.Value;
        if (managerUid == pending.OriginalUid)
        {
            return PersistFailure(pending, "The created manager UID equals the original person UID.", null, IsOriginalUnchanged(pending.OriginalUid));
        }

        return VerifyManagerIdentity(pending, managerUid);
    }

    private IdentityCreationOutcome AbandonToOutcome(
        OperationRecord pending,
        IdentityCreationStatus status)
    {
        var abandoned = AbandonPending(pending, out var cleanupError);
        var originalUnchanged = IsOriginalUnchanged(pending.OriginalUid);
        if (cleanupError is not null)
        {
            return Failed(cleanupError, abandoned, null, originalUnchanged);
        }

        return new IdentityCreationOutcome(
            status,
            abandoned,
            null,
            originalUnchanged,
            null);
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
        var originalRead = _dispatcher.Invoke(() => _profiles.ReadPerson(record.OriginalUid));
        if (!originalRead.Succeeded || originalRead.Value is null)
        {
            return Failed(originalRead.Error ?? "The original person is unavailable.", record, managerUid, false);
        }

        var capturedComparison = CompareCapturedOriginal(record.OriginalUid, originalRead.Value);
        if (capturedComparison == false)
        {
            return InvalidateIdentity(
                record,
                "The original person changed after identity verification.",
                managerUid,
                false);
        }

        var originalUnchanged = capturedComparison == true;

        var createdRead = ReadCreatedManagerUid();
        if (createdRead.Status is CreatedManagerUidReadStatus.Unreadable or CreatedManagerUidReadStatus.Invalid)
        {
            return Failed(
                createdRead.Error ?? "The live manager UID is unavailable.", record, managerUid, originalUnchanged);
        }

        if (createdRead.Status != CreatedManagerUidReadStatus.Read || !createdRead.Uid.HasValue)
        {
            return InvalidateIdentity(
                record,
                createdRead.Error ?? "The live manager UID is unavailable.",
                managerUid,
                originalUnchanged);
        }

        if (createdRead.Uid.Value != managerUid)
        {
            return InvalidateIdentity(
                record,
                "The live manager UID does not match the journaled manager UID.",
                managerUid,
                originalUnchanged);
        }

        var personaRead = _dispatcher.Invoke(_managerCreation.ReadPersona);
        if (!personaRead.Succeeded || personaRead.Value is null)
        {
            return Failed(
                personaRead.Error ?? "The manager persona is unavailable.",
                record,
                managerUid,
                originalUnchanged);
        }

        var verification = IdentityVerifier.VerifyManager(
            originalRead.Value.Identity,
            managerUid,
            personaRead.Value);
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
            true,
            null);
    }

    private IdentityCreationOutcome ResumeFailed(OperationRecord record)
    {
        var originalUnchanged = IsOriginalUnchanged(record.OriginalUid);
        return Failed(
            IdentityFailureCopy(
                record.Outcome ?? "Manager identity verification failed.",
                originalUnchanged),
            record,
            record.NewManagerUid,
            originalUnchanged);
    }

    private IdentityCreationOutcome VerifyCreatedManager(OperationRecord pending)
    {
        var managerUidRead = ReadCreatedManagerUid();
        if (managerUidRead.Status == CreatedManagerUidReadStatus.Unreadable)
        {
            return Failed(
                managerUidRead.Error ?? "The created manager UID is unreadable.",
                pending,
                null,
                IsOriginalUnchanged(pending.OriginalUid));
        }

        if (managerUidRead.Status != CreatedManagerUidReadStatus.Read || !managerUidRead.Uid.HasValue)
        {
            return PersistFailure(
                pending,
                managerUidRead.Error ?? "The created manager UID is unavailable or invalid.",
                null,
                IsOriginalUnchanged(pending.OriginalUid));
        }

        var managerUid = managerUidRead.Uid.Value;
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

    private IdentityCreationOutcome VerifyManagerIdentity(OperationRecord pending, int managerUid)
    {
        var originalRead = _dispatcher.Invoke(() => _profiles.ReadPerson(pending.OriginalUid));
        if (!originalRead.Succeeded || originalRead.Value is null)
        {
            return Failed(originalRead.Error ?? "The original person is unavailable.", pending, managerUid, false);
        }

        var capturedComparison = CompareCapturedOriginal(pending.OriginalUid, originalRead.Value);
        if (capturedComparison == false)
        {
            return PersistFailure(
                pending,
                "The original person changed during manager creation.",
                managerUid,
                false);
        }

        var originalUnchanged = capturedComparison == true;
        var personaRead = _dispatcher.Invoke(_managerCreation.ReadPersona);
        if (!personaRead.Succeeded || personaRead.Value is null)
        {
            return Failed(personaRead.Error ?? "The manager persona is unavailable.", pending, managerUid, originalUnchanged);
        }

        var transition = _stateMachine.VerifyIdentity(
            pending,
            originalRead.Value.Identity,
            managerUid,
            personaRead.Value);
        if (!transition.Succeeded)
        {
            return Failed(transition.Error!, pending, managerUid, originalUnchanged);
        }

        originalUnchanged = originalUnchanged || transition.Record!.State == OperationState.IdentityVerified;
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
                IdentityFailureCopy(
                    $"The operation outcome could not be recorded: {write.Error}",
                    originalUnchanged),
                transition.Record,
                managerUid,
                originalUnchanged);
        }

        return Failed(
            IdentityFailureCopy(
                transition.Record!.Outcome ?? error,
                originalUnchanged),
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
            var writeError = $"The operation outcome could not be recorded: {write.Error}";
            if (record.State == OperationState.IdentityVerificationFailed)
            {
                writeError = IdentityFailureCopy(writeError, originalUnchanged);
            }

            return Failed(writeError, record, managerUid, originalUnchanged);
        }

        return record.State == OperationState.IdentityVerified
            ? new IdentityCreationOutcome(
                IdentityCreationStatus.Verified,
                record,
                managerUid,
                originalUnchanged,
                null)
            : Failed(
                IdentityFailureCopy(
                    record.Outcome ?? "Manager identity verification failed.",
                    originalUnchanged),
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

    private bool? CompareCapturedOriginal(int originalUid, PersonRecord liveOriginal) =>
        _capturedOriginal is null
            ? null
            : _capturedOriginal.Identity.Uid != originalUid
                || PersonRecordComparer.AreEquivalent(_capturedOriginal, liveOriginal);

    private bool IsOriginalUnchanged(int originalUid)
    {
        var read = _dispatcher.Invoke(() => _profiles.ReadPerson(originalUid));
        return read.Succeeded && read.Value is not null
            && CompareCapturedOriginal(originalUid, read.Value) != false;
    }

    private CreatedManagerUidReadResult ReadCreatedManagerUid() =>
        _dispatcher.Invoke(_managerCreation.ReadCreatedManagerUid);

    private static string IdentityFailureCopy(string error, bool originalUnchanged)
    {
        var originalState = originalUnchanged
            ? "The original is unchanged."
            : "The original could not be confirmed unchanged.";
        return $"{error} {originalState} The operation is not ready for history transfer.";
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
