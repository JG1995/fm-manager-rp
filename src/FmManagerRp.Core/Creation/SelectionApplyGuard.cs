using System.Globalization;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.Operations;

namespace FmManagerRp.Core.Creation;

/// <summary>
/// Decides whether a selection may be applied now. A selection is for one moment only: the first
/// manager of a new single-player career is being created, and no earlier operation still needs
/// the journal. Everything is asked before the person or anything else is read or written.
/// </summary>
internal sealed class SelectionApplyGuard
{
    private const string NotTheFirstManager =
        "Existing-person selection is only available while the first manager of a new career is created.";

    private const string NoCareerYet = "Existing-person selection needs the career's database to be loaded first.";

    private readonly IManagerCreationPort _managerCreation;
    private readonly OperationJournal _journal;

    public SelectionApplyGuard(IManagerCreationPort managerCreation, OperationJournal journal)
    {
        _managerCreation = managerCreation;
        _journal = journal;
    }

    /// <summary>
    /// Says why a selection cannot be applied now, or null when it can. <paramref name="superseded"/>
    /// is then the pending operation the new one replaces in the journal, when there is one.
    /// </summary>
    public SelectionApplyOutcome? Refusal(out OperationRecord? superseded)
    {
        superseded = null;
        return WrongMoment() ?? EarlierOperationBlocking(out superseded);
    }

    /// <summary>
    /// Says why the running game is not at the one moment a selection is for, or null when it is: a
    /// single-player career whose database is loaded and which has no manager yet.
    /// </summary>
    private SelectionApplyOutcome? WrongMoment()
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
            _ => SelectionApplyOutcome.Failed($"Safe continuation is unavailable: {current.UnreadableReason}"),
        };
    }

    /// <summary>
    /// Says why an operation journaled earlier forbids a new one, or null when it does not. The career
    /// has no manager at this point, so a pending operation was never finished.
    /// </summary>
    private SelectionApplyOutcome? EarlierOperationBlocking(out OperationRecord? superseded)
    {
        superseded = null;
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
                superseded = earlier;
                return null;
            default:
                // The history and retirement steps still need this journal.
                return SelectionApplyOutcome.Rejected(
                    "An existing-person operation for person "
                    + earlier.OriginalUid.ToString(CultureInfo.InvariantCulture)
                    + " is still in progress in another career. It must finish before a new one can start.");
        }
    }
}
