using System;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.Operations;
using FmManagerRp.Core.People;

namespace FmManagerRp.Adapter.Creation;

public enum IdentitySliceStatus
{
    Completed = 1,
    Cancelled = 2,
    Failed = 3,
}

public sealed record IdentitySliceOutcome(
    IdentitySliceStatus Status,
    OperationRecord? Record,
    int? ManagerUid,
    bool OriginalUnchanged,
    string? Error);

/// <summary>
/// Research-quality proof for one hard-coded disposable person. It exercises the
/// identity-creation and cancellation path before the general picker exists.
/// </summary>
public sealed class IdentitySliceProof
{
    public const int HardCodedOriginalUid = 1003;

    private readonly ISelectionInterop _interop;
    private readonly SelectionContract _contract;
    private readonly OperationJournal _journal;
    private readonly IMainThreadDispatcher _dispatcher;
    private readonly OperationStateMachine _stateMachine;
    private readonly PersonProfileReader _profileReader;
    private readonly ManagerCreationReader _creationReader;
    private readonly ManagerCreationWriter _creationWriter;

    public IdentitySliceProof(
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
        _creationReader = new ManagerCreationReader(_interop, _contract);
        _creationWriter = new ManagerCreationWriter(_interop, _contract);
    }

    public IdentitySliceOutcome RunHardCoded(Func<bool> confirmCreation) =>
        Run(HardCodedOriginalUid, confirmCreation);

    public IdentitySliceOutcome Run(int originalUid, Func<bool> confirmCreation)
    {
        ArgumentNullException.ThrowIfNull(confirmCreation);

        var contractError = ContractVersionError();
        if (contractError is not null)
        {
            return Failed(contractError, null, null, true);
        }

        if (originalUid <= 0)
        {
            return Failed("The selected person UID must be positive.", null, null, true);
        }

        var originalRead = _dispatcher.Invoke(() => _profileReader.Read(originalUid));
        if (!originalRead.Succeeded)
        {
            return Failed(originalRead.Error!, null, null, true);
        }

        var original = originalRead.Value!;
        var persona = ManagerPersona.FromIdentity(original.Identity);
        var started = _stateMachine.StartIdentityOperation(_contract.GameBuild, originalUid);
        if (!started.Succeeded)
        {
            return Failed(started.Error!, null, null, true);
        }

        var pending = started.Record!;
        var journalWrite = _journal.Write(pending);
        if (!journalWrite.Succeeded)
        {
            return Failed(
                $"Safe continuation is unavailable: {journalWrite.Error}",
                null,
                null,
                true);
        }

        var applied = _dispatcher.Invoke(() => _creationWriter.ApplyPersona(persona));
        if (!applied.Succeeded)
        {
            var abandoned = AbandonPending(pending, out var cleanupError);
            var originalUnchanged = IsOriginalUnchanged(original);
            return Failed(Combine(applied.Error!, cleanupError), abandoned, null, originalUnchanged);
        }

        if (!confirmCreation())
        {
            var abandoned = AbandonPending(pending, out var cleanupError);
            var originalUnchanged = IsOriginalUnchanged(original);
            return cleanupError is null
                ? new IdentitySliceOutcome(IdentitySliceStatus.Cancelled, abandoned, null, originalUnchanged, null)
                : Failed(cleanupError, abandoned, null, originalUnchanged);
        }

        var committed = _dispatcher.Invoke(_creationWriter.CommitCreation);
        if (!committed.Succeeded)
        {
            var abandoned = AbandonPending(pending, out var cleanupError);
            var originalUnchanged = IsOriginalUnchanged(original);
            return Failed(Combine(committed.Error!, cleanupError), abandoned, null, originalUnchanged);
        }

        return VerifyCreatedManager(pending, original);
    }

    public IdentitySliceOutcome VerifyAfterReload(int originalUid, PersonRecord expectedOriginal)
    {
        ArgumentNullException.ThrowIfNull(expectedOriginal);

        var contractError = ContractVersionError();
        if (contractError is not null)
        {
            return Failed(contractError, null, null, true);
        }

        if (originalUid <= 0)
        {
            return Failed("The selected person UID must be positive.", null, null, true);
        }

        var journalRead = _journal.Read();
        if (journalRead.Status != JournalReadStatus.Valid || journalRead.Record is null)
        {
            return Failed(
                journalRead.Error ?? "No valid identity operation journal exists after reload.",
                null,
                null,
                true);
        }

        var record = journalRead.Record;
        if (record.State != OperationState.IdentityVerified || !record.NewManagerUid.HasValue)
        {
            return Failed("The journaled operation is not identity verified after reload.", record, null, true);
        }

        if (record.OriginalUid != originalUid)
        {
            return Failed("The journaled original UID does not match the expected original.", record, null, true);
        }

        var originalRead = _dispatcher.Invoke(() => _profileReader.Read(originalUid));
        if (!originalRead.Succeeded)
        {
            return Failed(originalRead.Error!, record, null, false);
        }

        var originalUnchanged = PersonRecordComparer.AreEquivalent(expectedOriginal, originalRead.Value);
        if (!originalUnchanged)
        {
            return Failed("The original person changed after save/reload.", record, null, false);
        }

        var managerUidRead = _dispatcher.Invoke(() => _creationReader.ReadNewManagerUid(originalUid));
        if (!managerUidRead.Succeeded)
        {
            return Failed(managerUidRead.Error!, record, null, originalUnchanged);
        }

        if (managerUidRead.Value != record.NewManagerUid.Value)
        {
            return Failed(
                "The live manager UID does not match the journaled manager UID.",
                record,
                null,
                originalUnchanged);
        }

        var personaRead = _dispatcher.Invoke(_creationReader.ReadPersona);
        if (!personaRead.Succeeded)
        {
            return Failed(personaRead.Error!, record, managerUidRead.Value, originalUnchanged);
        }

        var snapshot = personaRead.Value!;
        var readback = new PersonIdentity(
            managerUidRead.Value,
            snapshot.FirstName,
            snapshot.SecondName,
            string.Empty);
        var verification = IdentityVerifier.Verify(expectedOriginal.Identity, readback);
        if (!verification.Matches)
        {
            return Failed(verification.Error!, record, managerUidRead.Value, originalUnchanged);
        }

        return new IdentitySliceOutcome(
            IdentitySliceStatus.Completed,
            record,
            managerUidRead.Value,
            originalUnchanged,
            null);
    }

    private IdentitySliceOutcome VerifyCreatedManager(OperationRecord pending, PersonRecord original)
    {
        var originalUid = original.Identity.Uid;
        var managerUidRead = _dispatcher.Invoke(() => _creationReader.ReadNewManagerUid(originalUid));
        var originalUnchanged = IsOriginalUnchanged(original);
        if (!managerUidRead.Succeeded)
        {
            return PersistFailure(pending, managerUidRead.Error!, null, originalUnchanged);
        }

        var managerUid = managerUidRead.Value;
        var personaRead = _dispatcher.Invoke(_creationReader.ReadPersona);
        if (!personaRead.Succeeded)
        {
            return PersistFailure(pending, personaRead.Error!, managerUid, originalUnchanged);
        }

        if (!originalUnchanged)
        {
            return PersistFailure(
                pending,
                "The original person changed during manager creation.",
                managerUid,
                originalUnchanged);
        }

        var snapshot = personaRead.Value!;
        var readback = new PersonIdentity(managerUid, snapshot.FirstName, snapshot.SecondName, string.Empty);
        var transition = _stateMachine.VerifyIdentity(pending, original.Identity, readback);
        if (!transition.Succeeded)
        {
            return Failed(transition.Error!, pending, managerUid, originalUnchanged);
        }

        return PersistOutcome(transition.Record!, managerUid, originalUnchanged);
    }

    private IdentitySliceOutcome PersistFailure(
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

    private IdentitySliceOutcome PersistOutcome(OperationRecord record, int? managerUid, bool originalUnchanged)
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
            ? new IdentitySliceOutcome(IdentitySliceStatus.Completed, record, managerUid, originalUnchanged, null)
            : new IdentitySliceOutcome(
                IdentitySliceStatus.Failed,
                record,
                managerUid,
                originalUnchanged,
                record.Outcome ?? "Manager identity verification failed.");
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

    private bool IsOriginalUnchanged(PersonRecord original)
    {
        var read = _dispatcher.Invoke(() => _profileReader.Read(original.Identity.Uid));
        return read.Succeeded && PersonRecordComparer.AreEquivalent(original, read.Value);
    }

    private string? ContractVersionError() =>
        _contract.Version != SelectionContractCatalog.CurrentVersion
            ? $"Unsupported selection contract version {_contract.Version}."
            : null;

    private static IdentitySliceOutcome Failed(
        string error,
        OperationRecord? record,
        int? managerUid,
        bool originalUnchanged) =>
        new(IdentitySliceStatus.Failed, record, managerUid, originalUnchanged, error);

    private static string Combine(string? first, string? second)
    {
        if (string.IsNullOrWhiteSpace(first))
        {
            return second ?? "The operation failed.";
        }

        return string.IsNullOrWhiteSpace(second) ? first : $"{first} {second}";
    }
}
