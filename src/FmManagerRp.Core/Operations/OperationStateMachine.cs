using System;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Operations;

public sealed class OperationStateMachine
{
    private readonly Func<DateTimeOffset> _utcNow;

    public OperationStateMachine(Func<DateTimeOffset>? utcNow = null)
    {
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    }

    public OperationTransition StartIdentityOperation(string gameBuild, int originalUid, int? originalRecordHint)
    {
        if (string.IsNullOrWhiteSpace(gameBuild))
        {
            return OperationTransition.Rejected("A game build is required before starting an operation.");
        }

        if (originalUid <= 0)
        {
            return OperationTransition.Rejected("The original person UID must be a positive identifier.");
        }

        var now = _utcNow();
        var record = new OperationRecord(
            OperationJournal.CurrentVersion,
            gameBuild,
            originalUid,
            null,
            OperationState.IdentityPending,
            now,
            now,
            null,
            UsableRecordHint(originalRecordHint));
        return OperationTransition.Accepted(record);
    }

    /// <summary>
    /// Records whether <paramref name="manager"/>, read back from FM, is a separate person carrying
    /// <paramref name="expected"/>, the names and pronouns derived from <paramref name="original"/>.
    /// </summary>
    public OperationTransition VerifyIdentity(
        OperationRecord record,
        PersonIdentity original,
        ManagerPersona expected,
        PersonIdentity manager,
        bool? managerIsFemale,
        int? newManagerRecordHint)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(manager);

        if (record.State != OperationState.IdentityPending)
        {
            return OperationTransition.Rejected("Identity verification requires a pending identity operation.");
        }

        if (original.Uid != record.OriginalUid)
        {
            return OperationTransition.Rejected("The expected original identity does not match the captured original UID.");
        }

        var verification = IdentityVerifier.VerifyManager(original, expected, manager, managerIsFemale);
        var distinctManagerUid = DistinctManagerUid(record, manager.Uid);
        var next = record with
        {
            NewManagerUid = distinctManagerUid,
            NewManagerRecordHint = distinctManagerUid is null ? null : UsableRecordHint(newManagerRecordHint),
            State = verification.Matches ? OperationState.IdentityVerified : OperationState.IdentityVerificationFailed,
            UpdatedAtUtc = _utcNow(),
            Outcome = verification.Error,
        };
        return OperationTransition.Accepted(next);
    }

    public OperationTransition FailIdentity(OperationRecord record, string error, int? newManagerUid = null)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (record.State != OperationState.IdentityPending)
        {
            return OperationTransition.Rejected("Identity failure requires a pending identity operation.");
        }

        return OperationTransition.Accepted(record with
        {
            NewManagerUid = DistinctManagerUid(record, newManagerUid),
            State = OperationState.IdentityVerificationFailed,
            UpdatedAtUtc = _utcNow(),
            Outcome = string.IsNullOrWhiteSpace(error) ? "Identity verification failed." : error,
        });
    }

    public OperationTransition InvalidateIdentity(OperationRecord record, string error)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (record.State != OperationState.IdentityVerified)
        {
            return OperationTransition.Rejected("Only a verified identity operation can be invalidated.");
        }

        return OperationTransition.Accepted(record with
        {
            State = OperationState.IdentityVerificationFailed,
            UpdatedAtUtc = _utcNow(),
            Outcome = string.IsNullOrWhiteSpace(error)
                ? "The verified manager identity no longer matches live state."
                : error,
        });
    }

    public OperationTransition AbandonUncreated(OperationRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (record.State != OperationState.IdentityPending)
        {
            return OperationTransition.Rejected("Only an uncreated pending identity operation can be abandoned.");
        }

        return OperationTransition.Accepted(record with
        {
            State = OperationState.Abandoned,
            UpdatedAtUtc = _utcNow(),
            Outcome = "Abandoned before manager creation.",
        });
    }

    public OperationTransition BeginHistory(OperationRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (record.State != OperationState.IdentityVerified || !HasDistinctManagerUid(record))
        {
            return OperationTransition.Rejected("History requires a verified identity and a distinct manager UID.");
        }

        return OperationTransition.Accepted(record with
        {
            State = OperationState.HistoryPending,
            UpdatedAtUtc = _utcNow(),
            Outcome = null,
        });
    }

    public OperationTransition CompleteHistory(OperationRecord record, bool verified, string? error = null)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (record.State != OperationState.HistoryPending || !HasDistinctManagerUid(record))
        {
            return OperationTransition.Rejected("History completion requires a pending history operation.");
        }

        if (!verified && string.IsNullOrWhiteSpace(error))
        {
            error = "History verification failed.";
        }

        return OperationTransition.Accepted(record with
        {
            State = verified ? OperationState.HistoryVerified : OperationState.HistoryVerificationFailed,
            UpdatedAtUtc = _utcNow(),
            Outcome = verified ? null : error,
        });
    }

    public OperationTransition BeginRetirement(OperationRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (record.State != OperationState.HistoryVerified)
        {
            return OperationTransition.Rejected("Retirement requires a history-verified operation.");
        }

        if (!HasDistinctManagerUid(record))
        {
            return OperationTransition.Rejected("Retirement requires a known, distinct new manager UID.");
        }

        if (string.IsNullOrWhiteSpace(record.GameBuild))
        {
            return OperationTransition.Rejected("Retirement requires a captured game build.");
        }

        return OperationTransition.Accepted(record with
        {
            State = OperationState.RetirementPending,
            UpdatedAtUtc = _utcNow(),
            Outcome = null,
        });
    }

    // An equal or invalid manager UID is ambiguous, so it is never recorded as the new manager.
    private static int? DistinctManagerUid(OperationRecord record, int? managerUid) =>
        managerUid > 0 && managerUid != record.OriginalUid ? managerUid : null;

    // A hint only helps to find a person again, so an unusable one is dropped instead of failing the operation.
    private static int? UsableRecordHint(int? recordHint) =>
        recordHint >= 0 ? recordHint : null;

    private static bool HasDistinctManagerUid(OperationRecord record) =>
        record.NewManagerUid.HasValue
        && record.NewManagerUid.Value > 0
        && record.NewManagerUid.Value != record.OriginalUid;
}
