using System;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.Operations;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Core.Creation;

/// <summary>
/// Applies a confirmed existing-person selection to manager creation and follows the journaled
/// identity operation to its end. FM's own UI creates the manager; this class fills in the identity
/// beforehand and afterwards verifies, from live readback only, that the manager FM created is a
/// separate person carrying that identity. It never changes the original person. Its operations must
/// not overlap: the caller runs one at a time.
/// </summary>
public sealed class ExistingPersonIdentityCreation
{
    private const string NotCreatedYet = "FM has not created the manager yet.";

    private readonly IPersonProfilePort _profiles;
    private readonly IManagerCreationPort _managerCreation;
    private readonly OperationJournal _journal;
    private readonly OperationStateMachine _stateMachine;
    private readonly ICompatibilityGuard _compatibility;
    private readonly SelectionApplyGuard _applyGuard;
    private readonly CapturedOriginal _original;

    public ExistingPersonIdentityCreation(
        IPersonProfilePort profiles,
        IManagerCreationPort managerCreation,
        OperationJournal journal,
        OperationStateMachine? stateMachine = null,
        ICompatibilityGuard? compatibility = null)
    {
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _managerCreation = managerCreation ?? throw new ArgumentNullException(nameof(managerCreation));
        _journal = journal ?? throw new ArgumentNullException(nameof(journal));
        _stateMachine = stateMachine ?? new OperationStateMachine();
        _compatibility = compatibility ?? new UnsupportedCompatibilityGuard();
        _applyGuard = new SelectionApplyGuard(_managerCreation, _journal);
        _original = new CapturedOriginal(_profiles);
    }

    /// <summary>
    /// Fills the selected identity into manager creation, which is offered only while the first manager
    /// of a new single-player career is created. The original is re-read live and journaled before
    /// anything is written, so an interrupted creation can always be told apart from none.
    /// </summary>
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

        var refused = _applyGuard.Refusal(out var superseded);
        if (refused is not null)
        {
            return refused;
        }

        var liveRead = _profiles.ReadPerson(selected.Identity.Uid, selected.RecordHint);
        var validation = LiveSelectionRevalidator.Revalidate(
            selected,
            liveRead.Succeeded ? liveRead.Value : null,
            liveRead.Error);
        if (!validation.Succeeded || validation.Person is null)
        {
            return SelectionApplyOutcome.Rejected(validation.Error!);
        }

        var live = validation.Person;
        if (!ManagerPersona.TryFromPerson(live, out var plan, out var namingReason) || plan is null)
        {
            return SelectionApplyOutcome.Rejected(namingReason!);
        }

        var started = _stateMachine.StartIdentityOperation(
            _compatibility.GameBuild,
            live.Identity.Uid,
            live.RecordHint ?? selected.RecordHint);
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

        var applied = _managerCreation.ApplyIdentity(live, plan);
        if (!applied.Succeeded)
        {
            var refusal = applied.Error ?? "FM did not accept the selected identity.";
            if (applied.FormUnchanged && StillInPlace(superseded) is { } earlier)
            {
                return SelectionApplyOutcome.Failed(
                    $"{refusal} The earlier selection of {earlier.Identity.Name} is still in place.",
                    plan,
                    superseded);
            }

            var remaining = AbandonPending(pending, out var cleanupError);
            return SelectionApplyOutcome.Failed(Combine(refusal, cleanupError), plan, remaining);
        }

        _original.Capture(live);
        return SelectionApplyOutcome.Applied(
            plan,
            pending,
            plan.UnfilledLabels(applied.Refused ?? Array.Empty<PersonaField>()));
    }

    /// <summary>
    /// Verifies the manager once FM's own add-manager event was observed. Until FM answers who the
    /// manager is, the outcome is <see cref="IdentityCreationStatus.AwaitingManager"/> and the caller asks again.
    /// An operation left pending by an earlier run is abandoned when the manager is not its own.
    /// </summary>
    public IdentityCreationOutcome CompleteCreation()
    {
        var pending = PendingOperation(out var nothingPending);
        if (pending is null)
        {
            return nothingPending!;
        }

        var current = _managerCreation.ReadCurrentManager();
        return current.Status switch
        {
            CurrentManagerStatus.Read =>
                VerifyCreatedManager(pending, current, abandonWhenUnmatched: !_original.WasCapturedFor(pending)),
            CurrentManagerStatus.NoManager or CurrentManagerStatus.NoGame =>
                new IdentityCreationOutcome(IdentityCreationStatus.AwaitingManager, pending, null, false, NotCreatedYet),
            _ => Unreadable(current.UnreadableReason, pending, null),
        };
    }

    /// <summary>
    /// Ends the pending operation after FM aborted manager creation or its screens closed without a
    /// manager. A manager that exists after all is verified when it carries the selection's identity,
    /// and abandons the operation when it does not. FM's abort says that the creation this run
    /// applied the selection to is over, so whatever FM answers, and also when it cannot be read,
    /// the operation is from then on treated like one an earlier run left.
    /// </summary>
    public IdentityCreationOutcome CancelCreation()
    {
        var pending = PendingOperation(out var nothingPending);
        if (pending is null)
        {
            return nothingPending!;
        }

        try
        {
            var current = _managerCreation.ReadCurrentManager();
            return current.Status switch
            {
                CurrentManagerStatus.Read => VerifyCreatedManager(pending, current, abandonWhenUnmatched: true),
                CurrentManagerStatus.NoManager or CurrentManagerStatus.NoGame =>
                    Abandon(pending, IdentityCreationStatus.Cancelled),
                _ => Unreadable(current.UnreadableReason, pending, null),
            };
        }
        finally
        {
            // Only after the decision: the capture is what lets this outcome say that the
            // original is unchanged.
            _original.Forget();
        }
    }

    /// <summary>
    /// Continues the journaled operation at start-up and whenever a game was loaded or continued.
    /// The journal only says what was pending; what happened is decided from the live game.
    /// </summary>
    public IdentityCreationOutcome Resume()
    {
        var journalRead = _journal.Read();
        if (journalRead.Status == JournalReadStatus.Missing)
        {
            return IdentityCreationOutcome.None();
        }

        if (journalRead.Status != JournalReadStatus.Valid || journalRead.Record is null)
        {
            return Failed(Combine("Safe continuation is unavailable.", journalRead.Error), null, null);
        }

        var record = journalRead.Record;
        var compatibilityError = _compatibility.Check();
        if (compatibilityError is not null)
        {
            return Failed(compatibilityError, record, record.NewManagerUid);
        }

        return record.State switch
        {
            OperationState.IdentityPending => ResumePending(record),
            OperationState.IdentityVerified => ResumeVerified(record),
            OperationState.IdentityVerificationFailed => ReportRecordedFailure(record),
            _ => Failed(
                $"The journaled operation state {record.State} is not an identity selection state.",
                record,
                record.NewManagerUid),
        };
    }

    /// <summary>
    /// Puts the selection this run applied before back into the journal, after a later one that had
    /// replaced it there failed without changing the form: the form still holds its values, so its
    /// manager must still be verified. Returns its original, or null when there is no such selection
    /// or it could not be journaled again.
    /// </summary>
    private PersonRecord? StillInPlace(OperationRecord? superseded) =>
        superseded is not null
        && _original.CapturedFor(superseded) is { } earlier
        && _journal.Write(superseded).Succeeded
            ? earlier
            : null;

    /// <summary>Returns the pending identity operation, or null with the outcome that says why none can continue.</summary>
    private OperationRecord? PendingOperation(out IdentityCreationOutcome? nothingPending)
    {
        // The journal is asked first: FM also creates and aborts managers this feature has no part
        // in, and those are nothing to report, whatever build is running.
        var journalRead = _journal.Read();
        if (journalRead.Status is not (JournalReadStatus.Valid or JournalReadStatus.Missing))
        {
            nothingPending = Failed(Combine("Safe continuation is unavailable.", journalRead.Error), null, null);
            return null;
        }

        if (journalRead.Record is not { State: OperationState.IdentityPending } pending)
        {
            nothingPending = IdentityCreationOutcome.None();
            return null;
        }

        var compatibilityError = _compatibility.Check();
        if (compatibilityError is not null)
        {
            nothingPending = Failed(compatibilityError, pending, null);
            return null;
        }

        nothingPending = null;
        return pending;
    }

    private IdentityCreationOutcome ResumePending(OperationRecord pending)
    {
        var current = _managerCreation.ReadCurrentManager();
        return current.Status switch
        {
            // Without a game nothing can be decided, so the journal waits for one.
            CurrentManagerStatus.NoGame => IdentityCreationOutcome.None(),

            // The creation this run applied is still under way: FM has not added its manager yet,
            // and the completion or the cancel decides it. Abandoning it here would leave the
            // manager FM is about to create unverified.
            CurrentManagerStatus.NoManager when _original.WasCapturedFor(pending) => IdentityCreationOutcome.None(),
            CurrentManagerStatus.NoManager => Abandon(pending, IdentityCreationStatus.Abandoned),
            CurrentManagerStatus.Read => VerifyCreatedManager(pending, current, abandonWhenUnmatched: true),
            _ => Unreadable(current.UnreadableReason, pending, null),
        };
    }

    private IdentityCreationOutcome ResumeVerified(OperationRecord verified)
    {
        var managerUid = verified.NewManagerUid;
        var current = ReadManagerOfTheOperation(verified, managerUid, out var notItsCareer);
        if (current?.Manager is not { } manager)
        {
            return notItsCareer!;
        }

        var original = _original.Read(verified, out var originalError, out var originalIsAbsent);
        if (original is null)
        {
            // A career that does not hold the original is not the operation's own either.
            return originalIsAbsent
                ? IdentityCreationOutcome.None()
                : Unreadable(originalError, verified, managerUid);
        }

        if (!Verify(original, manager, current.IsFemale).Matches)
        {
            // The same id under another identity is another career: the first managers of two
            // careers on one database can share an id, and FM does not rename a manager. Nothing
            // about the verified operation changed, so the journal stays as it is.
            return IdentityCreationOutcome.None();
        }

        return new IdentityCreationOutcome(
            IdentityCreationStatus.Verified,
            verified,
            managerUid,
            _original.IsKeptBy(original) ?? true,
            null);
    }

    private IdentityCreationOutcome ReportRecordedFailure(OperationRecord failed)
    {
        // A failure recorded because the manager was the original itself holds no manager id of its own.
        if (ReadManagerOfTheOperation(failed, failed.NewManagerUid ?? failed.OriginalUid, out var notItsCareer) is null)
        {
            return notItsCareer!;
        }

        var originalUnchanged = _original.ConfirmUnchanged(failed);
        return Failed(
            IdentityFailureCopy(failed.Outcome ?? "Manager identity verification failed.", originalUnchanged),
            failed,
            failed.NewManagerUid,
            originalUnchanged);
    }

    /// <summary>
    /// Reads the loaded career's manager for an operation that was decided before. Null when that
    /// manager does not have <paramref name="managerUid"/>; <paramref name="otherwise"/> is then
    /// nothing to report, because another save proves nothing about the operation, or that FM could
    /// not be read.
    /// </summary>
    private CurrentManagerRead? ReadManagerOfTheOperation(
        OperationRecord record,
        int? managerUid,
        out IdentityCreationOutcome? otherwise)
    {
        otherwise = null;
        var current = _managerCreation.ReadCurrentManager();
        if (current.Status is CurrentManagerStatus.NoGame or CurrentManagerStatus.NoManager)
        {
            otherwise = IdentityCreationOutcome.None();
            return null;
        }

        if (current.Status != CurrentManagerStatus.Read || current.Manager is not { Uid: > 0 } manager)
        {
            otherwise = Unreadable(current.UnreadableReason, record, record.NewManagerUid);
            return null;
        }

        if (manager.Uid != managerUid)
        {
            otherwise = IdentityCreationOutcome.None();
            return null;
        }

        return current;
    }

    /// <summary>
    /// Decides the pending operation from the manager FM reports. An operation this run did not apply
    /// may meet a manager it never produced: another career's, or one the user created by hand. Such a
    /// manager, which does not carry the original's identity, abandons the operation instead of failing it.
    /// </summary>
    private IdentityCreationOutcome VerifyCreatedManager(
        OperationRecord pending,
        CurrentManagerRead current,
        bool abandonWhenUnmatched)
    {
        if (current.Manager is not { Uid: > 0 } manager)
        {
            return Unreadable(current.UnreadableReason, pending, null);
        }

        if (manager.Uid == pending.OriginalUid)
        {
            return PersistFailure(
                pending,
                "The created manager UID equals the original person UID.",
                null,
                _original.ConfirmUnchanged(pending));
        }

        var original = _original.Read(pending, out var originalError, out var originalIsAbsent);
        if (original is null)
        {
            if (!originalIsAbsent)
            {
                // The read failed, which says nothing about the career.
                return Unreadable(originalError, pending, manager.Uid);
            }

            return abandonWhenUnmatched
                ? Abandon(pending, IdentityCreationStatus.Abandoned)
                : Failed(originalError, pending, manager.Uid);
        }

        if (abandonWhenUnmatched && !Verify(original, manager, current.IsFemale).Matches)
        {
            return Abandon(pending, IdentityCreationStatus.Abandoned);
        }

        var unchanged = _original.IsKeptBy(original);
        if (unchanged == false)
        {
            return PersistFailure(pending, "The original person changed during manager creation.", manager.Uid, false);
        }

        if (!ManagerPersona.TryFromPerson(original, out var expected, out _) || expected is null)
        {
            return PersistFailure(pending, IdentityVerifier.NameMismatch, manager.Uid, unchanged == true);
        }

        var transition = _stateMachine.VerifyIdentity(
            pending,
            original.Identity,
            expected,
            manager,
            current.IsFemale,
            current.RecordHint);
        if (!transition.Succeeded)
        {
            return Failed(transition.Error!, pending, manager.Uid, unchanged == true);
        }

        // Without a capture from this session, the live original yielding the manager's names is the evidence.
        var verified = transition.Record!.State == OperationState.IdentityVerified;
        return Persist(pending, transition.Record, verified ? unchanged ?? true : unchanged == true);
    }

    /// <summary>Says whether the manager FM reports carries the names and pronouns that <paramref name="original"/> yields.</summary>
    private static IdentityVerificationResult Verify(PersonRecord original, PersonIdentity manager, bool? managerIsFemale) =>
        ManagerPersona.TryFromPerson(original, out var expected, out _) && expected is not null
            ? IdentityVerifier.VerifyManager(original.Identity, expected, manager, managerIsFemale)
            : IdentityVerificationResult.Failure(IdentityVerifier.NameMismatch);

    private IdentityCreationOutcome PersistFailure(
        OperationRecord pending,
        string error,
        int? managerUid,
        bool originalUnchanged)
    {
        var transition = _stateMachine.FailIdentity(pending, error, managerUid);
        return transition.Succeeded
            ? Persist(pending, transition.Record!, originalUnchanged)
            : Failed(transition.Error!, pending, managerUid, originalUnchanged);
    }

    /// <summary>Journals <paramref name="next"/> and reports it; when the write fails, <paramref name="journaled"/> is still what the journal holds.</summary>
    private IdentityCreationOutcome Persist(OperationRecord journaled, OperationRecord next, bool originalUnchanged)
    {
        var identityFailed = next.State == OperationState.IdentityVerificationFailed;
        var write = _journal.Write(next);
        if (!write.Succeeded)
        {
            var writeError = $"The operation outcome could not be recorded: {write.Error}";
            return Failed(
                identityFailed ? IdentityFailureCopy(writeError, originalUnchanged) : writeError,
                journaled,
                next.NewManagerUid,
                originalUnchanged);
        }

        return identityFailed
            ? Failed(
                IdentityFailureCopy(next.Outcome ?? "Manager identity verification failed.", originalUnchanged),
                next,
                next.NewManagerUid,
                originalUnchanged)
            : new IdentityCreationOutcome(IdentityCreationStatus.Verified, next, next.NewManagerUid, originalUnchanged, null);
    }

    private IdentityCreationOutcome Abandon(OperationRecord pending, IdentityCreationStatus status)
    {
        var originalUnchanged = _original.ConfirmUnchanged(pending);
        var remaining = AbandonPending(pending, out var cleanupError);
        return cleanupError is null
            ? new IdentityCreationOutcome(status, remaining, null, originalUnchanged, null)
            : Failed(cleanupError, remaining, null, originalUnchanged);
    }

    /// <summary>Clears the journal of an operation FM never created a manager for; returns the abandoned record, or the pending one when it could not be cleared.</summary>
    private OperationRecord AbandonPending(OperationRecord pending, out string? error)
    {
        var cleared = _journal.Clear();
        if (!cleared.Succeeded)
        {
            error = cleared.Error ?? "The journal could not be cleared.";
            return pending;
        }

        error = null;
        return _stateMachine.AbandonUncreated(pending).Record ?? pending;
    }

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
        bool originalUnchanged = false) =>
        new(IdentityCreationStatus.Failed, record, managerUid, originalUnchanged, error);

    /// <summary>A live read failed: nothing was decided, and <paramref name="record"/> is still what the journal holds.</summary>
    private static IdentityCreationOutcome Unreadable(string error, OperationRecord record, int? managerUid) =>
        new(IdentityCreationStatus.Unreadable, record, managerUid, false, error);

    private static string Combine(string first, string? second) =>
        string.IsNullOrWhiteSpace(second) ? first : $"{first} {second}";
}
