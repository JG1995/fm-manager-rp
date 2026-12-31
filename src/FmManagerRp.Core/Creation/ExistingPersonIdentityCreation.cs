using System;
using System.Globalization;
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

    private const string NotTheFirstManager =
        "Existing-person selection is only available while the first manager of a new career is created.";

    private const string NoCareerYet = "Existing-person selection needs the career's database to be loaded first.";

    private readonly IPersonProfilePort _profiles;
    private readonly IManagerCreationPort _managerCreation;
    private readonly OperationJournal _journal;
    private readonly OperationStateMachine _stateMachine;
    private readonly ICompatibilityGuard _compatibility;
    private PersonRecord? _capturedOriginal;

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

        var refused = WrongMomentForASelection() ?? EarlierOperationBlocking();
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
            var remaining = AbandonPending(pending, out var cleanupError);
            return SelectionApplyOutcome.Failed(
                Combine(applied.Error ?? "FM did not accept the selected identity.", cleanupError),
                plan,
                remaining);
        }

        _capturedOriginal = live;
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
                VerifyCreatedManager(pending, current, abandonWhenUnmatched: !WasAppliedInThisRun(pending)),
            CurrentManagerStatus.NoManager or CurrentManagerStatus.NoGame =>
                new IdentityCreationOutcome(IdentityCreationStatus.AwaitingManager, pending, null, false, NotCreatedYet),
            _ => Unreadable(UnreadableManager(current), pending, null),
        };
    }

    /// <summary>
    /// Ends the pending operation after FM aborted manager creation or its screens closed without a
    /// manager. A manager that exists after all is verified instead.
    /// </summary>
    public IdentityCreationOutcome CancelCreation()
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
                VerifyCreatedManager(pending, current, abandonWhenUnmatched: !WasAppliedInThisRun(pending)),
            CurrentManagerStatus.NoManager or CurrentManagerStatus.NoGame =>
                Abandon(pending, IdentityCreationStatus.Cancelled),
            _ => Unreadable(UnreadableManager(current), pending, null),
        };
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
    /// Says why the running game is not at the one moment a selection is for, or null when it is: a
    /// single-player career whose database is loaded and which has no manager yet.
    /// </summary>
    private SelectionApplyOutcome? WrongMomentForASelection()
    {
        var unsupportedGame = _managerCreation.UnsupportedGameReason();
        if (unsupportedGame is not null)
        {
            return SelectionApplyOutcome.Rejected(unsupportedGame);
        }

        var current = _managerCreation.ReadCurrentManager();
        return current.Status switch
        {
            CurrentManagerStatus.NoManager => null,
            CurrentManagerStatus.Read => SelectionApplyOutcome.Rejected(NotTheFirstManager),
            CurrentManagerStatus.NoGame => SelectionApplyOutcome.Rejected(NoCareerYet),
            _ => SelectionApplyOutcome.Failed($"Safe continuation is unavailable: {UnreadableManager(current)}"),
        };
    }

    /// <summary>
    /// Says why an operation journaled earlier forbids a new one, or null when it does not. The career
    /// has no manager at this point, so a pending operation was never finished.
    /// </summary>
    private SelectionApplyOutcome? EarlierOperationBlocking()
    {
        var journalRead = _journal.Read();
        if (journalRead.Status == JournalReadStatus.Missing)
        {
            return null;
        }

        if (journalRead.Status != JournalReadStatus.Valid || journalRead.Record is null)
        {
            return SelectionApplyOutcome.Failed($"Safe continuation is unavailable: {journalRead.Error}");
        }

        var earlier = journalRead.Record;
        switch (earlier.State)
        {
            case OperationState.IdentityVerificationFailed:
            case OperationState.Abandoned:
                // Nothing continues from these, so the new pending record replaces them.
                return null;
            case OperationState.IdentityPending:
                // Never finished: the user picked someone else or reopened the selector.
                return null;
            default:
                // The history and retirement steps still need this journal.
                return SelectionApplyOutcome.Rejected(
                    "An existing-person operation for person "
                    + earlier.OriginalUid.ToString(CultureInfo.InvariantCulture)
                    + " is still in progress in another career. It must finish before a new one can start.");
        }
    }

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
            CurrentManagerStatus.NoManager when WasAppliedInThisRun(pending) => IdentityCreationOutcome.None(),
            CurrentManagerStatus.NoManager => Abandon(pending, IdentityCreationStatus.Abandoned),
            CurrentManagerStatus.Read => VerifyCreatedManager(pending, current, abandonWhenUnmatched: true),
            _ => Unreadable(UnreadableManager(current), pending, null),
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

        var original = ReadOriginal(verified, out var originalError, out var originalIsAbsent);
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
            MatchesCapturedOriginal(original) ?? true,
            null);
    }

    private IdentityCreationOutcome ReportRecordedFailure(OperationRecord failed)
    {
        // A failure recorded because the manager was the original itself holds no manager id of its own.
        if (ReadManagerOfTheOperation(failed, failed.NewManagerUid ?? failed.OriginalUid, out var notItsCareer) is null)
        {
            return notItsCareer!;
        }

        var originalUnchanged = ConfirmOriginalUnchanged(failed);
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
            otherwise = Unreadable(UnreadableManager(current), record, record.NewManagerUid);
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
            return Unreadable(UnreadableManager(current), pending, null);
        }

        if (manager.Uid == pending.OriginalUid)
        {
            return PersistFailure(
                pending,
                "The created manager UID equals the original person UID.",
                null,
                ConfirmOriginalUnchanged(pending));
        }

        var original = ReadOriginal(pending, out var originalError, out var originalIsAbsent);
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

        var unchanged = MatchesCapturedOriginal(original);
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

    /// <summary>Reads the journaled original live. <paramref name="isAbsent"/> is true when the read worked and the career has no such person.</summary>
    private PersonRecord? ReadOriginal(OperationRecord record, out string error, out bool isAbsent)
    {
        var read = _profiles.ReadPerson(record.OriginalUid, record.OriginalRecordHint);
        isAbsent = read.Succeeded && read.Value is null;
        if (read.Succeeded && read.Value?.Identity is { } identity && identity.Uid == record.OriginalUid)
        {
            error = string.Empty;
            return read.Value;
        }

        error = read.Error ?? (isAbsent
            ? "The original person is not in the loaded career."
            : "The original person could not be read.");
        return null;
    }

    /// <summary>Says whether the manager FM reports carries the names and pronouns that <paramref name="original"/> yields.</summary>
    private static IdentityVerificationResult Verify(PersonRecord original, PersonIdentity manager, bool? managerIsFemale) =>
        ManagerPersona.TryFromPerson(original, out var expected, out _) && expected is not null
            ? IdentityVerifier.VerifyManager(original.Identity, expected, manager, managerIsFemale)
            : IdentityVerificationResult.Failure(IdentityVerifier.NameMismatch);

    /// <summary>True when this run applied the operation, which is when its original was captured.</summary>
    private bool WasAppliedInThisRun(OperationRecord pending) =>
        _capturedOriginal is not null && _capturedOriginal.Identity.Uid == pending.OriginalUid;

    /// <summary>Says whether a live read lost nothing of the original captured in this session; null when none was captured.</summary>
    private bool? MatchesCapturedOriginal(PersonRecord liveOriginal) =>
        _capturedOriginal is null || _capturedOriginal.Identity.Uid != liveOriginal.Identity.Uid
            ? null
            : PersonRecordComparer.KeepsIdentityAndHistoryOf(liveOriginal, _capturedOriginal);

    /// <summary>True only when the original captured in this session is read back live and has lost nothing.</summary>
    private bool ConfirmOriginalUnchanged(OperationRecord record)
    {
        if (_capturedOriginal is null || _capturedOriginal.Identity.Uid != record.OriginalUid)
        {
            return false;
        }

        var original = ReadOriginal(record, out _, out _);
        return original is not null && MatchesCapturedOriginal(original) == true;
    }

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
        var originalUnchanged = ConfirmOriginalUnchanged(pending);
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

    private static string UnreadableManager(CurrentManagerRead current) =>
        current.Error ?? "The career's manager could not be read.";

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
