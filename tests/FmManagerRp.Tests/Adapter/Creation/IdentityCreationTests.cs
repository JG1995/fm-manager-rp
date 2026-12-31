using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.Operations;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Creation;

public sealed class IdentityCreationTests
{
    private const int CreatedManagerUid = 2005;

    [Theory]
    [InlineData(1001, "Álex", "Sørensen")]
    [InlineData(1003, "若林", "蓮")]
    [InlineData(1002, "Mia", "O'Neil")]
    [InlineData(1007, "Retired", "Real")]
    public void CompleteCreation_RequiredIdentityMatrix_CreatesDistinctVerifiedManagerWithoutMutatingOriginal(
        int uid,
        string firstName,
        string secondName)
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(uid);
        var selected = ExistingPersonSelectionResult.ConfirmedSelection(originalBefore);

        var applied = env.Creation.Apply(selected);
        var outcome = env.Creation.CompleteCreation();

        Assert.True(applied.Succeeded);
        Assert.Equal(SelectionApplyStatus.Applied, applied.Status);
        Assert.True(outcome.Succeeded);
        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
        Assert.Null(outcome.Error);
        Assert.Equal(CreatedManagerUid, outcome.ManagerUid);
        Assert.NotEqual(uid, outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        var record = Assert.IsType<OperationRecord>(outcome.Record);
        Assert.Equal(OperationState.IdentityVerified, record.State);
        Assert.Equal(uid, record.OriginalUid);
        Assert.Equal(CreatedManagerUid, record.NewManagerUid);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.Equal(CreatedManagerUid, env.Journal.Read().Record!.NewManagerUid);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.Equal(2, env.Interop.PersonaWriteCount);
        Assert.Equal(new InteropStringValue(firstName), env.Interop.ManagerPersonaMembers["FirstName"]);
        Assert.Equal(new InteropStringValue(secondName), env.Interop.ManagerPersonaMembers["SecondName"]);
        Assert.Equal(new InteropIntegerValue(501), env.Interop.ManagerPersonaMembers["UID"]);
        Assert.False(env.Interop.ManagerPersonaMembers.ContainsKey("CareerStatsPerSeason"));
        Assert.False(env.Interop.ManagerPersonaMembers.ContainsKey("JobHistory"));
        Assert.False(env.Interop.ManagerPersonaMembers.ContainsKey("IsRetired"));
        var originalAfter = env.ReadPerson(uid);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, originalAfter));
        Assert.Equal(uid == 1007, originalAfter.Traits!.IsRetired);
    }

    [Fact]
    public void Resume_AfterSaveReloadAndContinue_PreservesVerifiedStateAndOriginal()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        Assert.Equal(IdentityCreationStatus.Verified, env.Creation.CompleteCreation().Status);
        var journalBefore = env.Journal.Read().Record!;
        var calls = new List<string>();
        env.Interop.OnInteropCall = calls.Add;

        var afterReload = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Verified, afterReload.Status);
        Assert.True(afterReload.Succeeded);
        Assert.Null(afterReload.Error);
        Assert.Equal(CreatedManagerUid, afterReload.ManagerUid);
        Assert.True(afterReload.OriginalUnchanged);
        Assert.Equal(journalBefore, afterReload.Record);
        Assert.Equal(journalBefore, env.Journal.Read().Record);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.Equal(2, env.Interop.PersonaWriteCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
        Assert.DoesNotContain(calls, call => call.StartsWith("WriteManagerPersona:", StringComparison.Ordinal));
        Assert.DoesNotContain("CommitManagerCreation", calls);

        calls.Clear();
        var afterContinue = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Verified, afterContinue.Status);
        Assert.Equal(journalBefore, afterContinue.Record);
        Assert.Equal(journalBefore, env.Journal.Read().Record);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.Equal(2, env.Interop.PersonaWriteCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
        Assert.DoesNotContain(calls, call => call.StartsWith("WriteManagerPersona:", StringComparison.Ordinal));
        Assert.DoesNotContain("CommitManagerCreation", calls);
    }

    [Fact]
    public void Resume_AfterExitBeforeManagerCreation_AbandonsPendingJournalWithoutMutation()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);

        var outcome = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Abandoned, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Null(outcome.Error);
        Assert.Null(outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.Abandoned, outcome.Record!.State);
        Assert.Equal(1001, outcome.Record.OriginalUid);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void Resume_PendingJournalWithUnreadableManagerUid_FailsWithoutClearingJournal()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        Assert.True(env.Interop.CommitManagerCreation().Succeeded);
        var pendingJournal = env.Journal.Read().Record!;
        env.Interop.CreatedManagerUidReadShouldFail = true;
        env.Interop.CreatedManagerUidReadFailure = "The manager UID is unreadable.";

        var outcome = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Contains("unreadable", outcome.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(pendingJournal, outcome.Record);
        Assert.Equal(JournalReadStatus.Valid, env.Journal.Read().Status);
        Assert.Equal(OperationState.IdentityPending, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.Equal(2, env.Interop.PersonaWriteCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void Resume_AfterExitAfterManagerCreation_PreservesFailedIdentityJournal()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        env.Interop.PendingManagerUid = 1001;
        var completed = env.Creation.CompleteCreation();
        Assert.Equal(IdentityCreationStatus.Failed, completed.Status);
        var journalBefore = env.Journal.Read().Record!;
        Assert.Equal(OperationState.IdentityVerificationFailed, journalBefore.State);

        var outcome = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
        Assert.Contains("original is unchanged", outcome.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not ready for history transfer", outcome.Error, StringComparison.OrdinalIgnoreCase);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(journalBefore, outcome.Record);
        Assert.Equal(journalBefore, env.Journal.Read().Record);
        Assert.Equal(OperationState.IdentityVerificationFailed, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.Equal(2, env.Interop.PersonaWriteCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void Resume_InterruptedAfterCommitBeforeOutcome_PersistsVerificationFromLiveReadback()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        Assert.True(env.Interop.CommitManagerCreation().Succeeded);
        Assert.Equal(OperationState.IdentityPending, env.Journal.Read().Record!.State);

        var outcome = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
        Assert.Equal(CreatedManagerUid, outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.IdentityVerified, outcome.Record!.State);
        Assert.Equal(CreatedManagerUid, outcome.Record.NewManagerUid);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.Equal(2, env.Interop.PersonaWriteCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void CompleteCreation_ManagerPersonaMismatch_MarksIdentityFailedAndPersists()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        env.Interop.OnInteropCall = name =>
        {
            if (string.Equals(name, "CommitManagerCreation", StringComparison.Ordinal))
            {
                env.Interop.ManagerPersonaMembers["FirstName"] = InteropValue.FromString("Wrong");
            }
        };

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
        Assert.Contains("original is unchanged", outcome.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not ready for history transfer", outcome.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(CreatedManagerUid, outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.IdentityVerificationFailed, outcome.Record!.State);
        Assert.Equal(CreatedManagerUid, outcome.Record.NewManagerUid);
        var journal = env.Journal.Read();
        Assert.Equal(JournalReadStatus.Valid, journal.Status);
        Assert.Equal(OperationState.IdentityVerificationFailed, journal.Record!.State);
        Assert.False(string.IsNullOrWhiteSpace(journal.Record.Outcome));
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void CompleteCreation_UnreadableManagerUidAfterCommit_LeavesPendingJournalAndCanRecover()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        var pendingJournal = env.Journal.Read().Record!;
        env.Interop.OnInteropCall = name =>
        {
            if (string.Equals(name, "CommitManagerCreation", StringComparison.Ordinal))
            {
                env.Interop.CreatedManagerUidReadShouldFail = true;
                env.Interop.CreatedManagerUidReadFailure = "The manager UID is unreadable.";
            }
        };

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Contains("unreadable", outcome.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Null(outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(pendingJournal, outcome.Record);
        Assert.Equal(pendingJournal, env.Journal.Read().Record);
        Assert.Equal(OperationState.IdentityPending, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));

        env.Interop.CreatedManagerUidReadShouldFail = false;
        var recovered = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Verified, recovered.Status);
        Assert.Equal(CreatedManagerUid, recovered.ManagerUid);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void CompleteCreation_RetryAfterUnreadablePostCommitManagerUid_VerifiesExistingManagerWithoutRecommitting()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        var pendingJournal = env.Journal.Read().Record!;
        env.Interop.OnInteropCall = name =>
        {
            if (string.Equals(name, "CommitManagerCreation", StringComparison.Ordinal))
            {
                env.Interop.CreatedManagerUidReadShouldFail = true;
                env.Interop.CreatedManagerUidReadFailure = "The manager UID is unreadable.";
            }
        };

        var first = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, first.Status);
        Assert.Equal(OperationState.IdentityPending, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);

        env.Interop.CreatedManagerUidReadShouldFail = false;
        env.Interop.OnInteropCall = null;
        var retried = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Verified, retried.Status);
        Assert.True(retried.Succeeded);
        Assert.Equal(CreatedManagerUid, retried.ManagerUid);
        Assert.True(retried.OriginalUnchanged);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.NotEqual(pendingJournal, retried.Record);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void CompleteCreation_RedundantOriginalReadFailure_DoesNotMarkOriginalChanged()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        var originalReadCount = 0;
        env.Interop.OnInteropCall = name =>
        {
            if (string.Equals(name, "CommitManagerCreation", StringComparison.Ordinal))
            {
                env.Interop.OnInteropCall = readCall =>
                {
                    if (string.Equals(readCall, "ReadPerson:UID", StringComparison.Ordinal))
                    {
                        originalReadCount++;
                        if (originalReadCount == 2)
                        {
                            env.Interop.People.Remove(1001);
                        }
                    }
                };
            }
        };

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
        Assert.True(outcome.Succeeded);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(1, originalReadCount);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.NotNull(env.Interop.People[1001]);
    }

    [Fact]
    public void CompleteCreation_UnreadableOriginalAfterCommit_LeavesPendingJournalAndCanRecover()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        var pendingJournal = env.Journal.Read().Record!;
        var originalMembers = env.Interop.People[1001];
        env.Interop.OnInteropCall = name =>
        {
            if (string.Equals(name, "CommitManagerCreation", StringComparison.Ordinal))
            {
                env.Interop.People.Remove(1001);
            }
        };

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
        Assert.False(outcome.OriginalUnchanged);
        Assert.Equal(CreatedManagerUid, outcome.ManagerUid);
        Assert.Equal(pendingJournal, outcome.Record);
        Assert.Equal(pendingJournal, env.Journal.Read().Record);
        Assert.Equal(OperationState.IdentityPending, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);

        env.Interop.People[1001] = originalMembers;
        env.Interop.OnInteropCall = null;
        var recovered = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Verified, recovered.Status);
        Assert.Equal(CreatedManagerUid, recovered.ManagerUid);
        Assert.True(recovered.OriginalUnchanged);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void CompleteCreation_UnreadablePersonaAfterCommit_LeavesPendingJournalAndCanRecover()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        var pendingJournal = env.Journal.Read().Record!;
        var firstName = env.Interop.ManagerPersonaMembers["FirstName"];
        env.Interop.OnInteropCall = name =>
        {
            if (string.Equals(name, "CommitManagerCreation", StringComparison.Ordinal))
            {
                env.Interop.ManagerPersonaMembers.Remove("FirstName");
            }
        };

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Contains("FirstName", outcome.Error, StringComparison.Ordinal);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(CreatedManagerUid, outcome.ManagerUid);
        Assert.Equal(pendingJournal, outcome.Record);
        Assert.Equal(pendingJournal, env.Journal.Read().Record);
        Assert.Equal(OperationState.IdentityPending, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);

        env.Interop.ManagerPersonaMembers["FirstName"] = firstName;
        env.Interop.OnInteropCall = null;
        var recovered = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Verified, recovered.Status);
        Assert.Equal(CreatedManagerUid, recovered.ManagerUid);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void CompleteCreation_WhenManagerAlreadyExists_VerifiesWithoutCommittingAgain()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        Assert.True(env.Interop.CommitManagerCreation().Succeeded);

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
        Assert.Equal(CreatedManagerUid, outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void CompleteCreation_WhenExistingManagerUidEqualsOriginal_MarksIdentityFailedWithoutCommitting()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        env.Interop.SetCreatedManagerUid(1001);

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.IdentityVerificationFailed, outcome.Record!.State);
        Assert.Equal(OperationState.IdentityVerificationFailed, env.Journal.Read().Record!.State);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void CompleteCreation_WhenCreatedManagerUidUnreadableBeforeCommit_FailsClosedWithoutCommitAndKeepsPending()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        var pendingJournal = env.Journal.Read().Record!;
        env.Interop.CreatedManagerUidReadShouldFail = true;
        env.Interop.CreatedManagerUidReadFailure = "The manager UID is unreadable.";

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Contains("unreadable", outcome.Error, StringComparison.OrdinalIgnoreCase);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(pendingJournal, outcome.Record);
        Assert.Equal(pendingJournal, env.Journal.Read().Record);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));

        env.Interop.CreatedManagerUidReadShouldFail = false;
        var recovered = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Verified, recovered.Status);
        Assert.Equal(CreatedManagerUid, recovered.ManagerUid);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
    }

    [Fact]
    public void CompleteCreation_WhenCreatedManagerUidInvalidBeforeCommit_FailsClosedWithoutCommitAndKeepsPending()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        var pendingJournal = env.Journal.Read().Record!;
        env.Interop.SetCreatedManagerUid(0);

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Contains("positive", outcome.Error, StringComparison.OrdinalIgnoreCase);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(pendingJournal, outcome.Record);
        Assert.Equal(pendingJournal, env.Journal.Read().Record);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));

        env.Interop.ClearCreatedManagerUid();
        var recovered = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Verified, recovered.Status);
        Assert.Equal(CreatedManagerUid, recovered.ManagerUid);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
    }

    [Fact]
    public void CompleteCreation_ManagerUidEqualToOriginal_MarksIdentityFailed()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        env.Interop.PendingManagerUid = 1001;

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Null(outcome.ManagerUid);
        Assert.Equal(OperationState.IdentityVerificationFailed, outcome.Record!.State);
        Assert.Null(outcome.Record.NewManagerUid);
        Assert.Equal(OperationState.IdentityVerificationFailed, env.Journal.Read().Record!.State);
        Assert.Null(env.Journal.Read().Record!.NewManagerUid);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void CompleteCreation_AmbiguousManagerUid_MarksIdentityFailed()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        env.Interop.PendingManagerUid = 0;

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.Null(outcome.ManagerUid);
        Assert.Equal(OperationState.IdentityVerificationFailed, outcome.Record!.State);
        Assert.Null(outcome.Record.NewManagerUid);
        Assert.Equal(OperationState.IdentityVerificationFailed, env.Journal.Read().Record!.State);
    }

    [Fact]
    public void CompleteCreation_OriginalChangedDuringCreation_FailsClosed()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        env.Interop.OnInteropCall = name =>
        {
            if (string.Equals(name, "CommitManagerCreation", StringComparison.Ordinal))
            {
                env.Interop.People[1001]["Name"] = InteropValue.FromString("Changed");
            }
        };

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.IdentityVerificationFailed, outcome.Record!.State);
        Assert.Equal(OperationState.IdentityVerificationFailed, env.Journal.Read().Record!.State);
    }

    [Fact]
    public void CompleteCreation_CommitRejectedByFmValidation_AbandonsJournalWithoutCompletedOperation()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        env.Interop.CommitShouldFail = true;
        env.Interop.CommitFailure = "First name is required.";

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Contains("First name is required.", outcome.Error, StringComparison.Ordinal);
        Assert.Null(outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.Abandoned, outcome.Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void CancelCreation_AfterApply_AbandonsJournalWithoutChangingOriginalOrCommitting()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);

        var outcome = env.Creation.CancelCreation();

        Assert.Equal(IdentityCreationStatus.Cancelled, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Null(outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.Abandoned, outcome.Record!.State);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
        Assert.Equal(IdentityCreationStatus.None, env.CreateService().Resume().Status);
    }

    [Fact]
    public void CancelCreation_WithCreatedManagerPresent_VerifiesInsteadOfAbandoning()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        Assert.True(env.Interop.CommitManagerCreation().Succeeded);

        var outcome = env.Creation.CancelCreation();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
        Assert.True(outcome.Succeeded);
        Assert.Equal(CreatedManagerUid, outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.IdentityVerified, outcome.Record!.State);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void CancelCreation_WhenLiveManagerUidUnreadable_KeepsPendingJournal()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        var pendingJournal = env.Journal.Read().Record!;
        env.Interop.CreatedManagerUidReadShouldFail = true;
        env.Interop.CreatedManagerUidReadFailure = "The manager UID is unreadable.";

        var outcome = env.Creation.CancelCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Contains("unreadable", outcome.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Null(outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(pendingJournal, outcome.Record);
        Assert.Equal(pendingJournal, env.Journal.Read().Record);
        Assert.Equal(OperationState.IdentityPending, env.Journal.Read().Record!.State);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));

        env.Interop.CreatedManagerUidReadShouldFail = false;
        var cancelled = env.CreateService().CancelCreation();

        Assert.Equal(IdentityCreationStatus.Cancelled, cancelled.Status);
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void CancelCreation_AfterGameUpdate_FailsClosedBeforeLiveReadsAndPreservesPendingJournal()
    {
        var current = SelectionContractCatalog.Current;
        var build = current.GameBuild;
        var members = current.Compatibility.RequiredInteropMembers.ToArray();
        using var env = new IdentityCreationEnvironment(
            compatibilityResolver: () => SelectionContractCatalog.Resolve(build, members));
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        var pendingJournal = env.Journal.Read().Record!;
        var personaWritesBefore = env.Interop.PersonaWriteCount;
        var calls = new List<string>();
        env.Interop.OnInteropCall = calls.Add;
        build = "27.9.9.9999999";

        var outcome = env.Creation.CancelCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Contains("build", outcome.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(calls);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Null(outcome.Record);
        Assert.Equal(pendingJournal, env.Journal.Read().Record);
        Assert.Equal(OperationState.IdentityPending, env.Journal.Read().Record!.State);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.Equal(personaWritesBefore, env.Interop.PersonaWriteCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));

        build = current.GameBuild;
        var cancelled = env.CreateService().CancelCreation();

        Assert.Equal(IdentityCreationStatus.Cancelled, cancelled.Status);
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
    }

    [Fact]
    public void CancelCreation_WithMissingRequiredInteropMember_FailsClosedBeforeLiveReadsAndPreservesPendingJournal()
    {
        var current = SelectionContractCatalog.Current;
        var missing = current.Compatibility.RequiredInteropMembers.First();
        var members = current.Compatibility.RequiredInteropMembers.ToArray();
        using var env = new IdentityCreationEnvironment(
            compatibilityResolver: () => SelectionContractCatalog.Resolve(current.GameBuild, members));
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        var pendingJournal = env.Journal.Read().Record!;
        var personaWritesBefore = env.Interop.PersonaWriteCount;
        var calls = new List<string>();
        env.Interop.OnInteropCall = calls.Add;
        members = members.Where(member => !string.Equals(member, missing, StringComparison.Ordinal)).ToArray();

        var outcome = env.Creation.CancelCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Contains(missing, outcome.Error, StringComparison.Ordinal);
        Assert.Empty(calls);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Null(outcome.Record);
        Assert.Equal(pendingJournal, env.Journal.Read().Record);
        Assert.Equal(OperationState.IdentityPending, env.Journal.Read().Record!.State);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.Equal(personaWritesBefore, env.Interop.PersonaWriteCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void CompleteCreation_WithoutPendingJournal_FailsBeforeCommit()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
        Assert.Null(outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        env.AssertNoManagerMutation();
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void CompleteCreation_JournalReadFailure_FailsBeforeCommit()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        File.WriteAllText(env.JournalPath, "not json");

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
        Assert.Null(outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        env.AssertNoManagerMutation();
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void CompleteCreation_JournalWriteFailure_DoesNotReportSuccess()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        env.BlockJournalTempPath();

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
        Assert.Equal(CreatedManagerUid, outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.IdentityPending, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
        env.UnblockJournalTempPath();

        var recovered = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Verified, recovered.Status);
        Assert.Equal(CreatedManagerUid, recovered.ManagerUid);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void Resume_JournalReadFailure_FailsClosedWithoutMutation()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        File.WriteAllText(env.JournalPath, "not json");

        var outcome = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
        Assert.Null(outcome.Record);
        Assert.Null(outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        env.AssertNoManagerMutation();
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void Apply_CustomizedOfflineOnlySelection_RejectedBeforeJournalAndMutation()
    {
        using var env = new IdentityCreationEnvironment();
        var selected = env.ReadPerson(1001);
        env.Interop.People.Remove(1001);

        var outcome = env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(selected));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Contains("live new-career source", outcome.Error, StringComparison.OrdinalIgnoreCase);
        env.AssertNoManagerMutation();
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
    }

    [Theory]
    [InlineData(1009)]
    [InlineData(1010)]
    public void Apply_UnreadableOrIncompleteLivePerson_RejectedBeforeJournalAndMutation(int uid)
    {
        using var env = new IdentityCreationEnvironment();
        var incomplete = new PersonRecord(
            new PersonIdentity(uid, "Incomplete", "Person", string.Empty),
            PersonHistory.Empty,
            PersonTraits.Real);

        var outcome = env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(incomplete));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
        env.AssertNoManagerMutation();
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
    }

    [Fact]
    public void Apply_MissingRequiredInteropMember_RejectedBeforeMutation()
    {
        var current = SelectionContractCatalog.Current;
        var missing = current.Compatibility.RequiredInteropMembers.First();
        var members = current.Compatibility.RequiredInteropMembers
            .Where(member => !string.Equals(member, missing, StringComparison.Ordinal))
            .ToArray();
        using var env = new IdentityCreationEnvironment(
            compatibilityResolver: () => SelectionContractCatalog.Resolve(current.GameBuild, members));
        var originalBefore = env.ReadPerson(1001);

        var outcome = env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Contains(missing, outcome.Error, StringComparison.Ordinal);
        env.AssertNoManagerMutation();
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
    }

    [Fact]
    public void CompleteCreation_AfterGameUpdate_FailsClosedBeforeCommitAndSucceedsWhenRestored()
    {
        var current = SelectionContractCatalog.Current;
        var build = current.GameBuild;
        var members = current.Compatibility.RequiredInteropMembers.ToArray();
        using var env = new IdentityCreationEnvironment(
            compatibilityResolver: () => SelectionContractCatalog.Resolve(build, members));
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        var pendingJournal = env.Journal.Read().Record!;
        build = "27.9.9.9999999";

        var failed = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, failed.Status);
        Assert.False(failed.Succeeded);
        Assert.Contains("build", failed.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.Equal(pendingJournal, env.Journal.Read().Record);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));

        build = current.GameBuild;
        var recovered = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Verified, recovered.Status);
        Assert.Equal(CreatedManagerUid, recovered.ManagerUid);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void Resume_AfterGameUpdate_FailsClosedWithoutChangingVerifiedJournal()
    {
        var current = SelectionContractCatalog.Current;
        var build = current.GameBuild;
        var members = current.Compatibility.RequiredInteropMembers.ToArray();
        using var env = new IdentityCreationEnvironment(
            compatibilityResolver: () => SelectionContractCatalog.Resolve(build, members));
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        Assert.Equal(IdentityCreationStatus.Verified, env.Creation.CompleteCreation().Status);
        var verifiedJournal = env.Journal.Read().Record!;
        build = "27.9.9.9999999";

        var outcome = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Contains("build", outcome.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(verifiedJournal, outcome.Record);
        Assert.Equal(verifiedJournal, env.Journal.Read().Record);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.Equal(2, env.Interop.PersonaWriteCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void Resume_VerifiedJournalWithLiveManagerMismatch_MarksIdentityFailed()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        Assert.Equal(IdentityCreationStatus.Verified, env.Creation.CompleteCreation().Status);
        env.Interop.ManagerPersonaMembers["SecondName"] = InteropValue.FromString("Someone Else");

        var outcome = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
        Assert.Equal(OperationState.IdentityVerificationFailed, env.Journal.Read().Record!.State);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void Resume_VerifiedJournalWithUnreadableManagerUid_KeepsJournalAndRecovers()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        Assert.Equal(IdentityCreationStatus.Verified, env.Creation.CompleteCreation().Status);
        var verifiedJournal = env.Journal.Read().Record!;
        env.Interop.CreatedManagerUidReadShouldFail = true;
        env.Interop.CreatedManagerUidReadFailure = "The manager UID is unreadable.";

        var outcome = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Contains("unreadable", outcome.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(CreatedManagerUid, outcome.ManagerUid);
        Assert.Equal(verifiedJournal, outcome.Record);
        Assert.Equal(verifiedJournal, env.Journal.Read().Record);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));

        env.Interop.CreatedManagerUidReadShouldFail = false;
        var recovered = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Verified, recovered.Status);
        Assert.Equal(verifiedJournal, recovered.Record);
        Assert.Equal(verifiedJournal, env.Journal.Read().Record);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.Equal(2, env.Interop.PersonaWriteCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }

    [Fact]
    public void Resume_VerifiedJournalWithInvalidManagerUid_KeepsJournalAndRecovers()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        Assert.Equal(IdentityCreationStatus.Verified, env.Creation.CompleteCreation().Status);
        var verifiedJournal = env.Journal.Read().Record!;
        env.Interop.SetCreatedManagerUid(0);

        var outcome = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Contains("positive", outcome.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(CreatedManagerUid, outcome.ManagerUid);
        Assert.Equal(verifiedJournal, outcome.Record);
        Assert.Equal(verifiedJournal, env.Journal.Read().Record);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));

        env.Interop.SetCreatedManagerUid(CreatedManagerUid);
        var recovered = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Verified, recovered.Status);
        Assert.Equal(verifiedJournal, recovered.Record);
        Assert.Equal(verifiedJournal, env.Journal.Read().Record);
    }

    [Fact]
    public void Resume_VerifiedJournalWithUnreadablePersona_KeepsJournalAndRecovers()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        Assert.Equal(IdentityCreationStatus.Verified, env.Creation.CompleteCreation().Status);
        var verifiedJournal = env.Journal.Read().Record!;
        var firstName = env.Interop.ManagerPersonaMembers["FirstName"];
        env.Interop.ManagerPersonaMembers.Remove("FirstName");

        var outcome = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Contains("FirstName", outcome.Error, StringComparison.Ordinal);
        Assert.Equal(verifiedJournal, outcome.Record);
        Assert.Equal(verifiedJournal, env.Journal.Read().Record);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));

        env.Interop.ManagerPersonaMembers["FirstName"] = firstName;
        var recovered = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Verified, recovered.Status);
        Assert.Equal(verifiedJournal, recovered.Record);
        Assert.Equal(verifiedJournal, env.Journal.Read().Record);
    }

    [Fact]
    public void Resume_VerifiedJournalFromFreshServiceWithChangedOriginal_ReportsOriginalUnconfirmed()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        Assert.Equal(IdentityCreationStatus.Verified, env.Creation.CompleteCreation().Status);
        env.Interop.People[1001]["Name"] = InteropValue.FromString("Changed");

        var outcome = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.False(outcome.OriginalUnchanged);
        Assert.DoesNotContain("The original is unchanged.", outcome.Error, StringComparison.Ordinal);
        Assert.Contains("could not be confirmed unchanged", outcome.Error, StringComparison.Ordinal);
        Assert.Equal(OperationState.IdentityVerificationFailed, env.Journal.Read().Record!.State);
    }

    [Fact]
    public void Resume_PendingJournalFromFreshServiceWithChangedOriginal_ReportsOriginalUnconfirmed()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        Assert.True(env.Interop.CommitManagerCreation().Succeeded);
        env.Interop.People[1001]["Name"] = InteropValue.FromString("Changed");

        var outcome = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.False(outcome.OriginalUnchanged);
        Assert.DoesNotContain("The original is unchanged.", outcome.Error, StringComparison.Ordinal);
        Assert.Contains("could not be confirmed unchanged", outcome.Error, StringComparison.Ordinal);
        Assert.Equal(OperationState.IdentityVerificationFailed, env.Journal.Read().Record!.State);
    }

    [Fact]
    public void Resume_VerifiedJournalWithUnreadableOriginal_KeepsJournalAndRecovers()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        Assert.Equal(IdentityCreationStatus.Verified, env.Creation.CompleteCreation().Status);
        var verifiedJournal = env.Journal.Read().Record!;
        var originalMembers = env.Interop.People[1001];
        env.Interop.People.Remove(1001);

        var outcome = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.False(outcome.OriginalUnchanged);
        Assert.Equal(verifiedJournal, outcome.Record);
        Assert.Equal(verifiedJournal, env.Journal.Read().Record);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);

        env.Interop.People[1001] = originalMembers;
        var recovered = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Verified, recovered.Status);
        Assert.True(recovered.OriginalUnchanged);
        Assert.Equal(verifiedJournal, recovered.Record);
        Assert.Equal(verifiedJournal, env.Journal.Read().Record);
    }
    [Fact]
    public void CompleteCreation_UnconfirmedPostSendManagerUid_LeavesPendingJournalAndFailsClosed()
    {
        using var env = new IdentityCreationEnvironment();
        var originalBefore = env.ReadPerson(1001);
        Assert.True(env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(originalBefore)).Succeeded);
        var pendingJournal = env.Journal.Read().Record!;
        env.Interop.CommitShouldBeUnconfirmed = true;

        var outcome = env.Creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Contains("confirm", outcome.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Null(outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(pendingJournal, outcome.Record);
        Assert.Equal(pendingJournal, env.Journal.Read().Record);
        Assert.Equal(OperationState.IdentityPending, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));

        env.Interop.CommitShouldBeUnconfirmed = false;
        env.Interop.SetCreatedManagerUid(CreatedManagerUid);
        var recovered = env.CreateService().Resume();

        Assert.Equal(IdentityCreationStatus.Verified, recovered.Status);
        Assert.Equal(CreatedManagerUid, recovered.ManagerUid);
        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadPerson(1001)));
    }
}
