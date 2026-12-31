using System;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.Operations;
using FmManagerRp.Core.People;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class OperationStateMachineTests
{
    private static readonly PersonIdentity Original = new(100, "Alex Morgan", "Morgan");
    private static readonly ManagerPersona ExpectedNames = TestPeople.Persona("Alex", "Morgan");
    private static readonly PersonIdentity Manager = new(200, "Alex Morgan", "Morgan");

    private readonly DateTimeOffset _clock = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
    private readonly OperationStateMachine _machine;

    public OperationStateMachineTests()
    {
        _machine = new OperationStateMachine(() => _clock);
    }

    [Fact]
    public void StartIdentityOperation_CreatesPendingJournalRecord()
    {
        var transition = _machine.StartIdentityOperation("27.1", 100, 48211);

        Assert.True(transition.Succeeded);
        var record = Assert.IsType<OperationRecord>(transition.Record);
        Assert.Equal(OperationJournal.CurrentVersion, record.JournalVersion);
        Assert.Equal("27.1", record.GameBuild);
        Assert.Equal(100, record.OriginalUid);
        Assert.Null(record.NewManagerUid);
        Assert.Equal(OperationState.IdentityPending, record.State);
        Assert.Equal(_clock, record.CreatedAtUtc);
        Assert.Equal(_clock, record.UpdatedAtUtc);
        Assert.Null(record.Outcome);
        Assert.Equal(48211, record.OriginalRecordHint);
        Assert.Null(record.NewManagerRecordHint);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1)]
    public void StartIdentityOperation_WithoutUsableRecordHint_StartsWithoutOne(int? originalRecordHint)
    {
        var transition = _machine.StartIdentityOperation("27.1", 100, originalRecordHint);

        Assert.True(transition.Succeeded);
        Assert.Equal(100, transition.Record!.OriginalUid);
        Assert.Null(transition.Record.OriginalRecordHint);
    }

    [Theory]
    [InlineData("", 100)]
    [InlineData(" ", 100)]
    [InlineData("27.1", 0)]
    [InlineData("27.1", -1)]
    public void StartIdentityOperation_RejectsInvalidCapture(string gameBuild, int originalUid)
    {
        var transition = _machine.StartIdentityOperation(gameBuild, originalUid, 48211);

        Assert.False(transition.Succeeded);
        Assert.Null(transition.Record);
        Assert.False(string.IsNullOrWhiteSpace(transition.Error));
    }

    [Fact]
    public void VerifyIdentity_MatchingDistinctManager_BecomesIdentityVerified()
    {
        var started = _machine.StartIdentityOperation("27.1", 100, 48211).Record!;
        var later = _clock.AddMinutes(1);
        var clockMachine = new OperationStateMachine(() => later);

        var transition = clockMachine.VerifyIdentity(started, Original, ExpectedNames, Manager, null, 509585);

        Assert.True(transition.Succeeded);
        Assert.Equal(OperationState.IdentityVerified, transition.Record!.State);
        Assert.Equal(200, transition.Record.NewManagerUid);
        Assert.Equal(509585, transition.Record.NewManagerRecordHint);
        Assert.Equal(48211, transition.Record.OriginalRecordHint);
        Assert.Equal(_clock, transition.Record.CreatedAtUtc);
        Assert.Equal(later, transition.Record.UpdatedAtUtc);
        Assert.Null(transition.Record.Outcome);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1)]
    public void VerifyIdentity_WithoutUsableManagerRecordHint_VerifiesWithoutOne(int? newManagerRecordHint)
    {
        var started = _machine.StartIdentityOperation("27.1", 100, null).Record!;

        var transition = _machine.VerifyIdentity(started, Original, ExpectedNames, Manager, null, newManagerRecordHint);

        Assert.Equal(OperationState.IdentityVerified, transition.Record!.State);
        Assert.Equal(200, transition.Record.NewManagerUid);
        Assert.Null(transition.Record.NewManagerRecordHint);
    }

    [Fact]
    public void VerifyIdentity_MismatchedName_MarksFailedWithoutAdvancing()
    {
        var started = _machine.StartIdentityOperation("27.1", 100, null).Record!;
        var mismatch = new PersonIdentity(200, "Someone Else", "Else");

        var transition = _machine.VerifyIdentity(started, Original, ExpectedNames, mismatch, null, 509585);

        Assert.True(transition.Succeeded);
        Assert.Equal(OperationState.IdentityVerificationFailed, transition.Record!.State);
        Assert.Equal(200, transition.Record.NewManagerUid);
        Assert.Equal("The new manager's name does not match the selected person.", transition.Record.Outcome);
        Assert.False(_machine.BeginHistory(transition.Record).Succeeded);
        Assert.False(_machine.BeginRetirement(transition.Record).Succeeded);
    }

    [Fact]
    public void VerifyIdentity_MismatchedPronouns_MarksFailedWithoutAdvancing()
    {
        var started = _machine.StartIdentityOperation("27.1", 100, null).Record!;

        var transition = _machine.VerifyIdentity(started, Original, ExpectedNames with { IsFemale = true }, Manager, false, 509585);

        Assert.True(transition.Succeeded);
        Assert.Equal(OperationState.IdentityVerificationFailed, transition.Record!.State);
        Assert.Equal(200, transition.Record.NewManagerUid);
        Assert.Equal("The new manager's pronouns do not match the selected person.", transition.Record.Outcome);
        Assert.False(_machine.BeginHistory(transition.Record).Succeeded);
    }

    [Fact]
    public void VerifyIdentity_EqualUid_FailsClosedAndDropsAmbiguousUid()
    {
        var started = _machine.StartIdentityOperation("27.1", 100, null).Record!;

        var transition = _machine.VerifyIdentity(started, Original, ExpectedNames, Manager with { Uid = Original.Uid }, null, 48211);

        Assert.True(transition.Succeeded);
        Assert.Equal(OperationState.IdentityVerificationFailed, transition.Record!.State);
        Assert.Null(transition.Record.NewManagerUid);
        Assert.Null(transition.Record.NewManagerRecordHint);
        Assert.Equal("The created manager UID equals the original person UID.", transition.Record.Outcome);
    }

    [Fact]
    public void VerifyIdentity_RequiresPendingState()
    {
        var verified = Verify();

        var transition = _machine.VerifyIdentity(verified, Original, ExpectedNames, Manager, null, null);

        Assert.False(transition.Succeeded);
        Assert.Null(transition.Record);
    }

    [Fact]
    public void VerifyIdentity_OriginalUidMismatch_RejectsUnmatchedCapture()
    {
        var started = _machine.StartIdentityOperation("27.1", 100, null).Record!;
        var otherOriginal = Original with { Uid = 101 };

        var transition = _machine.VerifyIdentity(started, otherOriginal, ExpectedNames, Manager, null, null);

        Assert.False(transition.Succeeded);
        Assert.Null(transition.Record);
    }

    [Fact]
    public void AbandonUncreated_Pending_BecomesAbandoned()
    {
        var started = _machine.StartIdentityOperation("27.1", 100, null).Record!;

        var transition = _machine.AbandonUncreated(started);

        Assert.True(transition.Succeeded);
        Assert.Equal(OperationState.Abandoned, transition.Record!.State);
        Assert.Equal(100, transition.Record.OriginalUid);
    }

    [Fact]
    public void AbandonUncreated_AfterIdentityVerified_IsRejected()
    {
        var verified = Verify();

        var transition = _machine.AbandonUncreated(verified);

        Assert.False(transition.Succeeded);
    }

    [Fact]
    public void InvalidateIdentity_Verified_BecomesFailedWithoutAdvancing()
    {
        var verified = Verify();

        var transition = _machine.InvalidateIdentity(verified, "Live manager changed.");

        Assert.True(transition.Succeeded);
        Assert.Equal(OperationState.IdentityVerificationFailed, transition.Record!.State);
        Assert.Equal(200, transition.Record.NewManagerUid);
        Assert.Equal("Live manager changed.", transition.Record.Outcome);
        Assert.False(_machine.BeginHistory(transition.Record).Succeeded);
    }

    [Fact]
    public void InvalidateIdentity_RequiresVerifiedState()
    {
        var pending = _machine.StartIdentityOperation("27.1", 100, null).Record!;

        var transition = _machine.InvalidateIdentity(pending, "Too early.");

        Assert.False(transition.Succeeded);
    }

    [Fact]
    public void BeginHistory_RequiresIdentityVerified()
    {
        var pending = _machine.StartIdentityOperation("27.1", 100, null).Record!;
        var failed = _machine.VerifyIdentity(
            pending,
            Original,
            ExpectedNames,
            new PersonIdentity(200, "Someone Else", "Else"),
            null,
            null).Record!;

        Assert.False(_machine.BeginHistory(pending).Succeeded);
        Assert.False(_machine.BeginHistory(failed).Succeeded);
        var history = _machine.BeginHistory(Verify());
        Assert.True(history.Succeeded);
        Assert.Equal(OperationState.HistoryPending, history.Record!.State);
    }

    [Fact]
    public void CompleteHistory_MarksVerifiedOrFailedWithoutAdvancingOnFailure()
    {
        var historyPending = _machine.BeginHistory(Verify()).Record!;

        var failed = _machine.CompleteHistory(historyPending, false, "History unreadable.");
        Assert.Equal(OperationState.HistoryVerificationFailed, failed.Record!.State);
        Assert.False(_machine.BeginRetirement(failed.Record).Succeeded);

        var verified = _machine.CompleteHistory(historyPending, true);
        Assert.Equal(OperationState.HistoryVerified, verified.Record!.State);
        Assert.Null(verified.Record.Outcome);
    }

    [Fact]
    public void CompleteHistory_RequiresHistoryPending()
    {
        var verifiedIdentity = Verify();

        var transition = _machine.CompleteHistory(verifiedIdentity, true);

        Assert.False(transition.Succeeded);
    }

    [Fact]
    public void BeginRetirement_RequiresHistoryVerifiedDistinctManagerUid()
    {
        var identityVerified = Verify();
        Assert.False(_machine.BeginRetirement(identityVerified).Succeeded);

        var historyPending = _machine.BeginHistory(identityVerified).Record!;
        Assert.False(_machine.BeginRetirement(historyPending).Succeeded);

        var historyVerified = _machine.CompleteHistory(historyPending, true).Record!;
        var retirement = _machine.BeginRetirement(historyVerified);
        Assert.True(retirement.Succeeded);
        Assert.Equal(OperationState.RetirementPending, retirement.Record!.State);

        var missingManagerUid = historyVerified with { NewManagerUid = null };
        Assert.False(_machine.BeginRetirement(missingManagerUid).Succeeded);
        var equalManagerUid = historyVerified with { NewManagerUid = historyVerified.OriginalUid };
        Assert.False(_machine.BeginRetirement(equalManagerUid).Succeeded);
    }

    [Fact]
    public void FailIdentity_Pending_BecomesIdentityVerificationFailed()
    {
        var started = _machine.StartIdentityOperation("27.1", 100, null).Record!;

        var transition = _machine.FailIdentity(started, "The original person changed.", 200);

        Assert.True(transition.Succeeded);
        Assert.Equal(OperationState.IdentityVerificationFailed, transition.Record!.State);
        Assert.Equal(200, transition.Record.NewManagerUid);
        Assert.Equal("The original person changed.", transition.Record.Outcome);
        Assert.False(_machine.BeginHistory(transition.Record).Succeeded);
    }

    [Fact]
    public void FailIdentity_EqualOrInvalidManagerUid_DropsAmbiguousUid()
    {
        var started = _machine.StartIdentityOperation("27.1", 100, null).Record!;

        var equal = _machine.FailIdentity(started, "Ambiguous.", 100);
        var nonPositive = _machine.FailIdentity(started, "Invalid.", 0);

        Assert.Equal(OperationState.IdentityVerificationFailed, equal.Record!.State);
        Assert.Null(equal.Record.NewManagerUid);
        Assert.Null(nonPositive.Record!.NewManagerUid);
    }

    [Fact]
    public void FailIdentity_RequiresPendingState()
    {
        var verified = Verify();

        var transition = _machine.FailIdentity(verified, "Too late.");

        Assert.False(transition.Succeeded);
    }

    private OperationRecord Verify() =>
        _machine.VerifyIdentity(
            _machine.StartIdentityOperation("27.1", 100, null).Record!,
            Original,
            ExpectedNames,
            Manager,
            null,
            null).Record!;
}
