using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FmManagerRp.Adapter.Lifecycle;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.Operations;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Lifecycle;

public sealed class SelectionLifecycleTests : IDisposable
{
    private const uint CreateGame = 5;
    private const uint LoadGame = 8;
    private const uint LoadedSaveGame = 10;
    private const uint ContinueGame = 13;
    private const uint AddManager = 65;
    private const uint AbortAddManager = 67;
    private const int ManagerUid = 2_000_000_005;

    private const string Verified =
        "Manager identity verified. The original person is unchanged and the operation is ready for history transfer.";

    private const string CancelledUnchanged = "Manager creation was cancelled; the original person is unchanged.";
    private const string CancelledNothingPending = "Manager creation was cancelled; no existing-person operation is pending.";

    private const string Abandoned = "An earlier existing-person selection was not used for a manager and is no longer pending.";

    private const string NotCheckedYet =
        "The new manager could not be checked yet: FM did not answer the read of 'GameCurrentManager'. "
        + "It is checked again when the career is loaded or continued.";

    private const string GaveUp =
        "FM did not report the new manager within 10 minutes. The existing-person operation stays pending "
        + "and is checked again when the career is loaded or continued.";

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    private static readonly PersonRecord Alex = TestPeople.Record(
        1001,
        "Álex Sørensen",
        "Sørensen",
        details: new PersonDetails(Job: "Player", Club: "Synthetic Athletic"),
        recordHint: 11);

    private readonly TemporaryJournal _journal = new();
    private readonly FakePersonProfilePort _people = new();
    private readonly FakeManagerCreationPort _fm = new();
    private readonly FakeCompatibilityGuard _compatibility = new();
    private readonly ManualClock _clock = new();
    private readonly MainThreadDispatcher _dispatcher = new();
    private readonly List<string> _reports = new();
    private int _gamesReplaced;

    public SelectionLifecycleTests()
    {
        _people.Put(Alex);
    }

    public void Dispose() => _journal.Dispose();

    [Fact]
    public void AddManager_WhileAnIdentityIsPending_VerifiesTheManagerFmCreated()
    {
        var creation = CreationWithPendingAlex();
        var lifecycle = Lifecycle(creation);
        _fm.CreateManagerFromAppliedNames(ManagerUid);

        lifecycle.OnEvent(AddManager);
        Assert.Empty(_reports);
        Run(lifecycle);

        Assert.Equal(new[] { Verified }, _reports);
        var journaled = _journal.Journal.Read().Record!;
        Assert.Equal(OperationState.IdentityVerified, journaled.State);
        Assert.Equal(ManagerUid, journaled.NewManagerUid);
    }

    [Fact]
    public void AddManager_WithoutAPendingIdentity_IsNotOurs_AndReadsNothing()
    {
        var lifecycle = Lifecycle(Creation());

        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        _clock.Advance(TimeSpan.FromSeconds(5));
        Run(lifecycle);

        Assert.Empty(_reports);
        Assert.Equal(0, _fm.CurrentManagerReads);
    }

    [Fact]
    public void AddManager_AfterAnIdentityWasVerified_IsNotOurs()
    {
        var creation = CreationWithPendingAlex();
        _fm.CreateManagerFromAppliedNames(ManagerUid);
        Assert.Equal(IdentityCreationStatus.Verified, creation.CompleteCreation().Status);
        var readsBefore = _fm.CurrentManagerReads;
        var lifecycle = Lifecycle(creation);

        lifecycle.OnEvent(AddManager);
        Run(lifecycle);

        Assert.Empty(_reports);
        Assert.Equal(readsBefore, _fm.CurrentManagerReads);
    }

    [Fact]
    public void AddManager_WhileAnOperationFromAnEarlierRunIsPending_AndTheManagerIsNotItsOwn_AbandonsIt()
    {
        // FM closed before the manager was created; now the user creates a manager by hand.
        CreationWithPendingAlex();
        var lifecycle = Lifecycle(Creation());
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "Mia O'Neil", "O'Neil"), 3);

        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        var reads = _fm.CurrentManagerReads;
        _clock.Advance(TimeSpan.FromSeconds(5));
        Run(lifecycle);

        // Nothing was cancelled: the manager was created, only not from that selection.
        Assert.Equal(new[] { Abandoned }, _reports);
        Assert.Equal(JournalReadStatus.Missing, _journal.Journal.Read().Status);
        Assert.Equal(reads, _fm.CurrentManagerReads);
    }

    [Fact]
    public void AddManager_UntilFmAnswersWhoTheManagerIs_AsksAgainOnceASecond()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());
        var readsBefore = _fm.CurrentManagerReads;

        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        Assert.Equal(readsBefore + 1, _fm.CurrentManagerReads);

        // Ticks arrive every frame; only a second's wait brings the next attempt.
        for (var frame = 0; frame < 9; frame++)
        {
            _clock.Advance(TimeSpan.FromMilliseconds(100));
            Run(lifecycle);
        }

        Assert.Equal(readsBefore + 1, _fm.CurrentManagerReads);

        _clock.Advance(TimeSpan.FromMilliseconds(100));
        Run(lifecycle);
        Assert.Equal(readsBefore + 2, _fm.CurrentManagerReads);

        _fm.CreateManagerFromAppliedNames(ManagerUid);
        _clock.Advance(Second);
        Run(lifecycle);

        Assert.Equal(new[] { Verified }, _reports);
        Assert.Equal(readsBefore + 3, _fm.CurrentManagerReads);

        _clock.Advance(TimeSpan.FromSeconds(5));
        Run(lifecycle);
        Assert.Equal(readsBefore + 3, _fm.CurrentManagerReads);
    }

    [Fact]
    public void AddManager_WhenTheManagerNeverAppears_GivesUpAfterTenMinutes_AndLeavesTheJournal()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());

        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        for (var second = 0; second < 599; second++)
        {
            _clock.Advance(Second);
            Run(lifecycle);
        }

        Assert.Empty(_reports);

        _clock.Advance(Second);
        Run(lifecycle);

        Assert.Equal(new[] { GaveUp }, _reports);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);
        var readsAfter = _fm.CurrentManagerReads;

        _clock.Advance(TimeSpan.FromMinutes(1));
        Run(lifecycle);

        Assert.Equal(readsAfter, _fm.CurrentManagerReads);
        Assert.Single(_reports);
    }

    [Fact]
    public void AddManager_ThatEndsInAFailure_StopsAsking_AndReportsIt()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());
        _compatibility.Error = "Unsupported game build '27.3.0'.";

        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        var reads = _fm.CurrentManagerReads;
        _clock.Advance(TimeSpan.FromSeconds(5));
        Run(lifecycle);

        Assert.Equal(new[] { "Identity creation failed: Unsupported game build '27.3.0'." }, _reports);
        Assert.Equal(reads, _fm.CurrentManagerReads);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);
    }

    [Fact]
    public void AddManager_WhenAReadDoesNotAnswer_AsksAgain_AndVerifiesOnceFmAnswers()
    {
        // The first attempts run while FM is busiest; one read it does not answer decides nothing.
        var lifecycle = Lifecycle(CreationWithPendingAlex());
        var readsBefore = _fm.CurrentManagerReads;
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer the read of 'GameCurrentManager'.");

        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        for (var second = 0; second < 5; second++)
        {
            _clock.Advance(Second);
            Run(lifecycle);
        }

        Assert.Empty(_reports);
        Assert.Equal(readsBefore + 6, _fm.CurrentManagerReads);

        _fm.CreateManagerFromAppliedNames(ManagerUid);
        _clock.Advance(Second);
        Run(lifecycle);

        Assert.Equal(new[] { Verified }, _reports);
        Assert.Equal(OperationState.IdentityVerified, _journal.Journal.Read().Record!.State);
    }

    [Fact]
    public void AddManager_WhenEveryReadForThirtySecondsDoesNotAnswer_SaysSoOnce_AndLeavesTheJournalPending()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer the read of 'GameCurrentManager'.");

        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        for (var second = 0; second < 29; second++)
        {
            _clock.Advance(Second);
            Run(lifecycle);
        }

        Assert.Empty(_reports);

        _clock.Advance(Second);
        Run(lifecycle);

        Assert.Equal(new[] { NotCheckedYet }, _reports);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);
        var reads = _fm.CurrentManagerReads;

        _clock.Advance(TimeSpan.FromMinutes(1));
        Run(lifecycle);

        Assert.Equal(reads, _fm.CurrentManagerReads);
        Assert.Single(_reports);

        // The next load or continue checks it again.
        _fm.CreateManagerFromAppliedNames(ManagerUid);
        lifecycle.OnEvent(ContinueGame);
        _clock.Advance(TimeSpan.FromSeconds(2));
        Run(lifecycle);

        Assert.Equal(new[] { NotCheckedYet, Verified }, _reports);
    }

    [Fact]
    public void AddManager_UnansweredReadsBetweenAnswers_DoNotAddUpToTheThirtySeconds()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());
        var unreadable = CurrentManagerRead.Unreadable("FM did not answer the read of 'GameCurrentManager'.");

        lifecycle.OnEvent(AddManager);
        for (var round = 0; round < 4; round++)
        {
            // Twenty seconds without an answer, then FM says that there is no manager yet.
            _fm.CurrentManager = unreadable;
            for (var second = 0; second < 20; second++)
            {
                Run(lifecycle);
                _clock.Advance(Second);
            }

            _fm.CurrentManager = CurrentManagerRead.NoManager();
            Run(lifecycle);
            _clock.Advance(Second);
        }

        Assert.Empty(_reports);

        _fm.CreateManagerFromAppliedNames(ManagerUid);
        Run(lifecycle);

        Assert.Equal(new[] { Verified }, _reports);
    }

    [Fact]
    public void AbortAddManager_WhenAReadDoesNotAnswer_AsksAgain_AndCancelsOnceFmAnswers()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());
        var readsBefore = _fm.CurrentManagerReads;
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer the read of 'GameCurrentManager'.");

        lifecycle.OnEvent(AbortAddManager);
        Run(lifecycle);
        for (var second = 0; second < 5; second++)
        {
            _clock.Advance(Second);
            Run(lifecycle);
        }

        Assert.Empty(_reports);
        Assert.Equal(readsBefore + 6, _fm.CurrentManagerReads);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);

        _fm.CurrentManager = CurrentManagerRead.NoManager();
        _clock.Advance(Second);
        Run(lifecycle);

        // The abort ended this run's claim at once, so "unchanged" is no longer said of the original.
        Assert.Equal(new[] { CancelledNothingPending }, _reports);
        Assert.Equal(JournalReadStatus.Missing, _journal.Journal.Read().Status);
    }

    [Fact]
    public void AbortAddManager_WhenEveryReadForThirtySecondsDoesNotAnswer_SaysSoOnce_AndLeavesTheJournalPending()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer the read of 'GameCurrentManager'.");

        lifecycle.OnEvent(AbortAddManager);
        Run(lifecycle);
        for (var second = 0; second < 29; second++)
        {
            _clock.Advance(Second);
            Run(lifecycle);
        }

        Assert.Empty(_reports);

        _clock.Advance(Second);
        Run(lifecycle);

        Assert.Equal(new[] { NotCheckedYet }, _reports);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);
        var reads = _fm.CurrentManagerReads;

        _clock.Advance(TimeSpan.FromMinutes(1));
        Run(lifecycle);

        Assert.Equal(reads, _fm.CurrentManagerReads);
        Assert.Single(_reports);

        // The next load or continue finds an operation whose creation was aborted: an earlier one.
        _fm.CurrentManager = CurrentManagerRead.NoManager();
        lifecycle.OnEvent(ContinueGame);
        _clock.Advance(TimeSpan.FromSeconds(2));
        Run(lifecycle);

        Assert.Equal(new[] { NotCheckedYet, Abandoned }, _reports);
        Assert.Equal(JournalReadStatus.Missing, _journal.Journal.Read().Status);
    }

    [Fact]
    public void AbortThatCouldNotBeRead_ThenAManagerMadeByHandInTheSameRun_AbandonsTheSelection_AndDoesNotFailIt()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer the read of 'GameCurrentManager'.");
        lifecycle.OnEvent(AbortAddManager);
        Run(lifecycle);
        _clock.Advance(TimeSpan.FromMinutes(5));
        Run(lifecycle);

        // The user starts another career in the same run and creates a manager by hand.
        lifecycle.OnEvent(CreateGame);
        Run(lifecycle);
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "Mia O'Neil", "O'Neil"), 3);
        lifecycle.OnEvent(AddManager);
        Run(lifecycle);

        Assert.Equal(new[] { NotCheckedYet, Abandoned }, _reports);
        Assert.Equal(JournalReadStatus.Missing, _journal.Journal.Read().Status);
    }

    [Fact]
    public void AddManager_SeenWhileAnAbortIsAskedAgain_WaitsForTheCancelToDecide()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer the read of 'GameCurrentManager'.");
        lifecycle.OnEvent(AbortAddManager);
        Run(lifecycle);

        // A manager made by hand right away; FM answers again from the next second on.
        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        Assert.Empty(_reports);
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "Mia O'Neil", "O'Neil"), 3);
        _clock.Advance(Second);
        Run(lifecycle);
        Run(lifecycle);

        Assert.Equal(new[] { Abandoned }, _reports);
        Assert.Equal(JournalReadStatus.Missing, _journal.Journal.Read().Status);
    }

    [Fact]
    public void AbortAddManager_SeenAgainWhileItsCancelIsAskedAgain_StartsItsThirtySecondsAfresh()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer the read of 'GameCurrentManager'.");
        lifecycle.OnEvent(AbortAddManager);
        Run(lifecycle);
        for (var second = 0; second < 20; second++)
        {
            _clock.Advance(Second);
            Run(lifecycle);
        }

        lifecycle.OnEvent(AbortAddManager);
        for (var second = 0; second < 29; second++)
        {
            _clock.Advance(Second);
            Run(lifecycle);
        }

        Assert.Empty(_reports);

        _clock.Advance(Second);
        Run(lifecycle);
        _clock.Advance(Second);
        Run(lifecycle);

        Assert.Equal(new[] { NotCheckedYet }, _reports);
    }

    [Fact]
    public void ResumeThatCannotReadFm_SaysSoOnce_HoweverOftenItFindsTheSame()
    {
        CreationWithPendingAlex();
        var lifecycle = Lifecycle(Creation());
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer the read of 'GameCurrentManager'.");

        for (var press = 0; press < 3; press++)
        {
            lifecycle.OnEvent(ContinueGame);
            _clock.Advance(TimeSpan.FromSeconds(2));
            Run(lifecycle);
        }

        Assert.Equal(new[] { NotCheckedYet }, _reports);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);
    }

    [Fact]
    public void AddManager_SeenAgainWhileCompleting_StartsNoSecondCompletion()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());
        var readsBefore = _fm.CurrentManagerReads;

        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        Run(lifecycle);

        Assert.Equal(readsBefore + 1, _fm.CurrentManagerReads);
    }

    [Fact]
    public void AbortAddManager_CancelsThePendingIdentity()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());

        lifecycle.OnEvent(AbortAddManager);
        Run(lifecycle);

        Assert.Equal(new[] { CancelledUnchanged }, _reports);
        Assert.Equal(JournalReadStatus.Missing, _journal.Journal.Read().Status);
    }

    [Fact]
    public void AbortAddManager_WhenTheOriginalWasNotCapturedInThisSession_DoesNotClaimItIsUnchanged()
    {
        CreationWithPendingAlex();
        var lifecycle = Lifecycle(Creation());

        lifecycle.OnEvent(AbortAddManager);
        Run(lifecycle);

        Assert.Equal(new[] { CancelledNothingPending }, _reports);
        Assert.Equal(JournalReadStatus.Missing, _journal.Journal.Read().Status);
    }

    [Fact]
    public void AbortAddManager_WithoutAPendingIdentity_ReportsNothing()
    {
        var lifecycle = Lifecycle(Creation());

        lifecycle.OnEvent(AbortAddManager);
        Run(lifecycle);

        Assert.Empty(_reports);
        Assert.Equal(0, _fm.CurrentManagerReads);
    }

    [Theory]
    [InlineData(AddManager)]
    [InlineData(AbortAddManager)]
    public void ManagerFmAddsOrAbortsOnAnUnsupportedBuild_WithoutAPendingIdentity_ReportsNothing(uint eventId)
    {
        _compatibility.Error = "Unsupported game build '27.3.0'.";
        var lifecycle = Lifecycle(Creation());

        lifecycle.OnEvent(eventId);
        Run(lifecycle);

        Assert.Empty(_reports);
        Assert.Equal(0, _fm.CurrentManagerReads);
    }

    [Fact]
    public void AddManager_OnAnUnsupportedBuild_WhileAnIdentityIsPending_ReportsWhy_AndStopsAsking()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());
        _compatibility.Error = "Unsupported game build '27.3.0'.";
        var readsBefore = _fm.CurrentManagerReads;

        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        _clock.Advance(TimeSpan.FromSeconds(5));
        Run(lifecycle);

        Assert.Equal(new[] { "Identity creation failed: Unsupported game build '27.3.0'." }, _reports);
        Assert.Equal(readsBefore, _fm.CurrentManagerReads);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);
    }

    [Fact]
    public void AbortAddManager_WhileCompleting_EndsTheCompletion()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());
        lifecycle.OnEvent(AddManager);
        Run(lifecycle);

        lifecycle.OnEvent(AbortAddManager);
        Run(lifecycle);
        var reads = _fm.CurrentManagerReads;
        _clock.Advance(TimeSpan.FromSeconds(5));
        Run(lifecycle);

        Assert.Equal(new[] { CancelledUnchanged }, _reports);
        Assert.Equal(reads, _fm.CurrentManagerReads);
    }

    [Theory]
    [InlineData(LoadedSaveGame)]
    [InlineData(ContinueGame)]
    public void LoadedAndContinueEvents_ResumeTheJournaledOperation_OnceTheyWentQuiet(uint eventId)
    {
        CreationWithPendingAlex();
        var lifecycle = Lifecycle(Creation());

        lifecycle.OnEvent(eventId);
        Run(lifecycle);
        _clock.Advance(TimeSpan.FromMilliseconds(1999));
        Run(lifecycle);

        Assert.Empty(_reports);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        Run(lifecycle);

        // The loaded career has no manager for it: FM exited before the manager was created.
        Assert.Equal(new[] { Abandoned }, _reports);
        Assert.Equal(JournalReadStatus.Missing, _journal.Journal.Read().Status);
    }

    [Theory]
    [InlineData(CreateGame, 1)]
    [InlineData(LoadGame, 1)]
    [InlineData(LoadedSaveGame, 1)]
    [InlineData(ContinueGame, 0)]
    [InlineData(AddManager, 0)]
    [InlineData(AbortAddManager, 0)]
    public void GameThatIsCreatedOrLoaded_IsToldAtOnce_SoWhatWasReadOfTheLastOneIsForgotten(uint eventId, int told)
    {
        var lifecycle = Lifecycle(Creation());

        lifecycle.OnEvent(eventId);

        Assert.Equal(told, _gamesReplaced);
    }

    [Fact]
    public void LoadThatStarts_AsksForNoResume_BecauseTheCareerIsNotLoadedYet()
    {
        CreationWithPendingAlex();
        var readsBefore = _fm.CurrentManagerReads;
        var lifecycle = Lifecycle(Creation());

        lifecycle.OnEvent(LoadGame);
        for (var second = 0; second < 30; second++)
        {
            Run(lifecycle);
            _clock.Advance(Second);
        }

        Assert.Empty(_reports);
        Assert.Equal(readsBefore, _fm.CurrentManagerReads);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);
    }

    [Fact]
    public void LoadThatStarts_WithdrawsAResumeThatIsDue_UntilTheLoadHasEnded()
    {
        CreationWithPendingAlex();
        var readsBefore = _fm.CurrentManagerReads;
        var lifecycle = Lifecycle(Creation());

        // A resume is asked for, and before it runs another save starts to load.
        lifecycle.OnEvent(ContinueGame);
        _clock.Advance(Second);
        Run(lifecycle);
        lifecycle.OnEvent(LoadGame);
        _clock.Advance(TimeSpan.FromSeconds(30));
        Run(lifecycle);

        // A half-loaded career that answers "no manager" would have abandoned the operation.
        Assert.Empty(_reports);
        Assert.Equal(readsBefore, _fm.CurrentManagerReads);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);

        lifecycle.OnEvent(LoadedSaveGame);
        _clock.Advance(TimeSpan.FromSeconds(2));
        Run(lifecycle);

        Assert.Equal(readsBefore + 1, _fm.CurrentManagerReads);
    }

    [Fact]
    public void Start_ResumesOnce()
    {
        CreationWithPendingAlex();
        _fm.CurrentManager = CurrentManagerRead.NoGame();
        var readsBefore = _fm.CurrentManagerReads;
        var lifecycle = Lifecycle(Creation());

        Run(lifecycle);
        Assert.Equal(readsBefore, _fm.CurrentManagerReads);

        lifecycle.Start();
        Run(lifecycle);
        _clock.Advance(TimeSpan.FromSeconds(10));
        Run(lifecycle);

        // Without a game nothing is decided: the journal waits, and nothing is reported.
        Assert.Equal(readsBefore + 1, _fm.CurrentManagerReads);
        Assert.Empty(_reports);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);
    }

    [Fact]
    public void BurstOfLoadEvents_IsOneResume()
    {
        CreationWithPendingAlex();
        _fm.CurrentManager = CurrentManagerRead.NoGame();
        var readsBefore = _fm.CurrentManagerReads;
        var lifecycle = Lifecycle(Creation());
        lifecycle.Start();

        foreach (var eventId in new[] { LoadGame, LoadedSaveGame, ContinueGame, ContinueGame })
        {
            lifecycle.OnEvent(eventId);
            Run(lifecycle);
            _clock.Advance(TimeSpan.FromMilliseconds(1500));
            Run(lifecycle);
        }

        Assert.Equal(readsBefore, _fm.CurrentManagerReads);

        _clock.Advance(TimeSpan.FromMilliseconds(500));
        Run(lifecycle);
        _clock.Advance(TimeSpan.FromSeconds(10));
        Run(lifecycle);

        Assert.Equal(readsBefore + 1, _fm.CurrentManagerReads);
    }

    [Fact]
    public void LoadEventsFurtherApart_AreSeparateResumes()
    {
        CreationWithPendingAlex();
        _fm.CurrentManager = CurrentManagerRead.NoGame();
        var readsBefore = _fm.CurrentManagerReads;
        var lifecycle = Lifecycle(Creation());

        lifecycle.OnEvent(LoadedSaveGame);
        _clock.Advance(TimeSpan.FromSeconds(2));
        Run(lifecycle);
        lifecycle.OnEvent(ContinueGame);
        _clock.Advance(TimeSpan.FromSeconds(2));
        Run(lifecycle);

        Assert.Equal(readsBefore + 2, _fm.CurrentManagerReads);
    }

    [Fact]
    public void ResumeBetweenTheApplyAndFmsAddManagerEvent_DoesNotAbandonTheOperation()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());

        // The order of FM's events around a new career's first manager is not established.
        lifecycle.OnEvent(ContinueGame);
        _clock.Advance(TimeSpan.FromSeconds(2));
        Run(lifecycle);

        Assert.Empty(_reports);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);

        _fm.CreateManagerFromAppliedNames(ManagerUid);
        lifecycle.OnEvent(AddManager);
        Run(lifecycle);

        Assert.Equal(new[] { Verified }, _reports);
        Assert.Equal(OperationState.IdentityVerified, _journal.Journal.Read().Record!.State);
    }

    [Fact]
    public void ResumeAskedForWhileCompleting_IsLeftToTheCompletion()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());
        lifecycle.OnEvent(AddManager);
        Run(lifecycle);

        // A resume now would find no manager and abandon the operation FM is about to finish.
        lifecycle.OnEvent(ContinueGame);
        for (var second = 0; second < 5; second++)
        {
            _clock.Advance(Second);
            Run(lifecycle);
        }

        Assert.Empty(_reports);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);

        _fm.CreateManagerFromAppliedNames(ManagerUid);
        _clock.Advance(Second);
        Run(lifecycle);
        var reads = _fm.CurrentManagerReads;
        _clock.Advance(TimeSpan.FromSeconds(10));
        Run(lifecycle);

        // The completion decided the operation; the resume asked for meanwhile has nothing left to decide.
        Assert.Equal(new[] { Verified }, _reports);
        Assert.Equal(reads, _fm.CurrentManagerReads);
    }

    [Fact]
    public void ResumeAskedForWhileCompleting_DoesNotAbandonTheOperation_WhenTheCompletionFails()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());
        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        lifecycle.OnEvent(ContinueGame);
        _clock.Advance(Second);
        Run(lifecycle);

        // A failure ends the completion while the career is still being made.
        _compatibility.Error = "Unsupported game build '27.3.0'.";
        _clock.Advance(Second);
        Run(lifecycle);
        _compatibility.Error = null;
        _clock.Advance(TimeSpan.FromSeconds(10));
        Run(lifecycle);
        Run(lifecycle);

        Assert.Equal(new[] { "Identity creation failed: Unsupported game build '27.3.0'." }, _reports);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);

        // The next load or continue decides it.
        _fm.CreateManagerFromAppliedNames(ManagerUid);
        lifecycle.OnEvent(ContinueGame);
        _clock.Advance(TimeSpan.FromSeconds(2));
        Run(lifecycle);

        Assert.Equal(Verified, _reports[^1]);
        Assert.Equal(OperationState.IdentityVerified, _journal.Journal.Read().Record!.State);
    }

    [Fact]
    public void ResumeAskedForWhileCompleting_DoesNotAbandonTheOperation_WhenTheCompletionGivesUp()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());
        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        lifecycle.OnEvent(ContinueGame);
        for (var second = 0; second < 600; second++)
        {
            _clock.Advance(Second);
            Run(lifecycle);
        }

        _clock.Advance(TimeSpan.FromSeconds(10));
        Run(lifecycle);
        Run(lifecycle);

        Assert.Equal(new[] { GaveUp }, _reports);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);
    }

    [Fact]
    public void ResumeAskedForJustBeforeTheManagerIsAdded_IsLeftToTheCompletion()
    {
        var lifecycle = Lifecycle(CreationWithPendingAlex());

        lifecycle.OnEvent(ContinueGame);
        _clock.Advance(Second);
        Run(lifecycle);
        lifecycle.OnEvent(AddManager);
        for (var second = 0; second < 5; second++)
        {
            Run(lifecycle);
            _clock.Advance(Second);
        }

        Assert.Empty(_reports);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);
    }

    [Fact]
    public void ResumeAskedForWhileAManagerThatIsNotOursIsAdded_StillRuns()
    {
        var creation = CreationWithPendingAlex();
        _fm.CreateManagerFromAppliedNames(ManagerUid);
        Assert.Equal(IdentityCreationStatus.Verified, creation.CompleteCreation().Status);
        var readsBefore = _fm.CurrentManagerReads;
        var lifecycle = Lifecycle(creation);

        // Nothing is pending, so the manager FM adds now is not this plugin's.
        lifecycle.OnEvent(ContinueGame);
        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        Assert.Equal(readsBefore, _fm.CurrentManagerReads);

        _clock.Advance(TimeSpan.FromSeconds(2));
        Run(lifecycle);

        Assert.Equal(readsBefore + 1, _fm.CurrentManagerReads);
        Assert.Equal(new[] { Verified }, _reports);
    }

    [Fact]
    public void ResumeThatFindsWhatWasAlreadyTold_DoesNotTellItAgain()
    {
        var creation = CreationWithPendingAlex();
        var readsBefore = _fm.CurrentManagerReads;
        var lifecycle = Lifecycle(creation);
        _fm.CreateManagerFromAppliedNames(ManagerUid);
        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        Assert.Equal(new[] { Verified }, _reports);

        // Every continue of the career finds the same verified identity.
        for (var press = 0; press < 3; press++)
        {
            lifecycle.OnEvent(ContinueGame);
            _clock.Advance(TimeSpan.FromSeconds(2));
            Run(lifecycle);
        }

        Assert.Equal(new[] { Verified }, _reports);
        Assert.Equal(readsBefore + 4, _fm.CurrentManagerReads);
    }

    [Fact]
    public void ResumeInAnotherCareerThanTheVerifiedIdentitys_TellsNothing()
    {
        var creation = CreationWithPendingAlex();
        var lifecycle = Lifecycle(creation);
        _fm.CreateManagerFromAppliedNames(ManagerUid);
        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        var journalBefore = _journal.Journal.Read().Record;

        // Another save is loaded: that says nothing about the operation.
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid + 1, "Mia O'Neil", "O'Neil"), 3);
        for (var press = 0; press < 3; press++)
        {
            lifecycle.OnEvent(LoadedSaveGame);
            _clock.Advance(TimeSpan.FromSeconds(2));
            Run(lifecycle);
        }

        Assert.Equal(new[] { Verified }, _reports);
        Assert.Equal(journalBefore, _journal.Journal.Read().Record);

        // Back in the first career the verified identity is what was told last, so it is no news either.
        _fm.CreateManagerFromAppliedNames(ManagerUid);
        lifecycle.OnEvent(LoadedSaveGame);
        _clock.Advance(TimeSpan.FromSeconds(2));
        Run(lifecycle);

        Assert.Equal(new[] { Verified }, _reports);
    }

    [Fact]
    public void Operations_NeverOverlap()
    {
        var worker = new QueuedRunner();
        var lifecycle = Lifecycle(CreationWithPendingAlex(), worker);

        lifecycle.OnEvent(AbortAddManager);
        lifecycle.OnEvent(AddManager);
        lifecycle.OnEvent(ContinueGame);
        _clock.Advance(TimeSpan.FromSeconds(3));
        lifecycle.Tick();
        lifecycle.Tick();
        Assert.Equal(1, worker.Pending);

        // The operation ran, but its outcome has not reached the game's thread yet.
        worker.RunAll();
        lifecycle.Tick();
        Assert.Equal(0, worker.Pending);

        _dispatcher.Pump();
        Assert.Equal(new[] { CancelledUnchanged }, _reports);

        lifecycle.Tick();
        lifecycle.Tick();
        Assert.Equal(1, worker.Pending);
    }

    [Fact]
    public void Apply_StartsAtTheNextTick_AndTellsItsOutcomeOnTheGamesThread()
    {
        var worker = new QueuedRunner();
        var lifecycle = Lifecycle(Creation(), worker);
        var told = new List<SelectionApplyOutcome>();

        lifecycle.Apply(ExistingPersonSelectionResult.ConfirmedSelection(Alex), told.Add);
        Assert.Equal(0, worker.Pending);

        lifecycle.Tick();
        Assert.Equal(1, worker.Pending);
        Assert.Empty(_fm.Applied);

        // The selection was applied, but its outcome has not reached the game's thread yet.
        worker.RunAll();
        Assert.Single(_fm.Applied);
        Assert.Empty(told);

        _dispatcher.Pump();
        var outcome = Assert.Single(told);
        Assert.True(outcome.Succeeded, outcome.Error);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);
        Assert.Empty(_reports);
    }

    [Fact]
    public void Apply_WaitsForTheOperationThatIsRunning()
    {
        var worker = new QueuedRunner();
        var lifecycle = Lifecycle(Creation(), worker);
        var told = new List<SelectionApplyOutcome>();
        lifecycle.OnEvent(AbortAddManager);
        lifecycle.Tick();

        lifecycle.Apply(ExistingPersonSelectionResult.ConfirmedSelection(Alex), told.Add);
        lifecycle.Tick();
        Assert.Equal(1, worker.Pending);

        // The cancel ran, but until its outcome is back on the game's thread nothing else starts.
        worker.RunAll();
        lifecycle.Tick();
        Assert.Equal(0, worker.Pending);

        _dispatcher.Pump();
        lifecycle.Tick();
        Assert.Equal(1, worker.Pending);
        worker.RunAll();
        _dispatcher.Pump();

        Assert.True(Assert.Single(told).Succeeded);
    }

    [Fact]
    public void Apply_GoesBeforeEveryOtherOperationThatWaits()
    {
        var worker = new QueuedRunner();
        var lifecycle = Lifecycle(Creation(), worker);
        var told = new List<SelectionApplyOutcome>();
        lifecycle.Start();
        lifecycle.OnEvent(AbortAddManager);
        lifecycle.OnEvent(AddManager);
        lifecycle.Apply(ExistingPersonSelectionResult.ConfirmedSelection(Alex), told.Add);

        lifecycle.Tick();
        worker.RunAll();
        _dispatcher.Pump();

        // Had the cancel, the completion or the resume gone first, nothing would be applied yet.
        Assert.True(Assert.Single(told).Succeeded);
        Assert.Empty(_reports);

        // The cancel FM asked for comes next and ends the operation that was just applied.
        Run(lifecycle, worker);
        Assert.Equal(new[] { CancelledUnchanged }, _reports);
    }

    [Fact]
    public void Applies_AskedForOneAfterTheOther_RunInThatOrder()
    {
        var mia = TestPeople.Record(1002, "Mia O'Neil", "O'Neil", recordHint: 12);
        _people.Put(mia);
        var lifecycle = Lifecycle(Creation());
        var told = new List<string>();

        lifecycle.Apply(ExistingPersonSelectionResult.ConfirmedSelection(Alex), _ => told.Add("Álex"));
        lifecycle.Apply(ExistingPersonSelectionResult.ConfirmedSelection(mia), _ => told.Add("Mia"));
        Run(lifecycle);
        Assert.Equal(new[] { "Álex" }, told);

        Run(lifecycle);
        Assert.Equal(new[] { "Álex", "Mia" }, told);
        Assert.Equal(new[] { 1001, 1002 }, _fm.Applied.Select(applied => applied.Person.Identity.Uid));
        Assert.Equal(1002, _journal.Journal.Read().Record!.OriginalUid);
    }

    [Fact]
    public void ApplyThatThrows_IsToldAsAFailureInOneLine_AndLaterOperationsStillRun()
    {
        var thrownByTheGame = new TargetInvocationException(new InvalidOperationException(
            "The manager reference is gone.\n--- BEGIN IL2CPP STACK TRACE ---\n  at FM.UI.GameReference.get_Instance"));
        var broken = true;
        var lifecycle = Lifecycle(
            new ExistingPersonIdentityCreation(
                _people,
                new BreakableManagerPort(_fm, () => broken, thrownByTheGame),
                _journal.Journal,
                compatibility: _compatibility));
        var told = new List<SelectionApplyOutcome>();

        lifecycle.Apply(ExistingPersonSelectionResult.ConfirmedSelection(Alex), told.Add);
        Run(lifecycle);

        var failed = Assert.Single(told);
        Assert.Equal(SelectionApplyStatus.Failed, failed.Status);
        Assert.Equal("The selection could not be applied: The manager reference is gone.", failed.Error);
        Assert.Empty(_fm.Applied);
        Assert.Empty(_reports);

        broken = false;
        lifecycle.Apply(ExistingPersonSelectionResult.ConfirmedSelection(Alex), told.Add);
        Run(lifecycle);

        Assert.True(told[1].Succeeded, told[1].Error);
    }

    [Fact]
    public void OperationThatThrows_IsReported_AndLaterOperationsStillRun()
    {
        CreationWithPendingAlex();
        var broken = true;
        var lifecycle = Lifecycle(
            new ExistingPersonIdentityCreation(
                _people,
                new BreakableManagerPort(_fm, () => broken),
                _journal.Journal,
                compatibility: _compatibility));

        lifecycle.OnEvent(AbortAddManager);
        Run(lifecycle);

        Assert.Equal(new[] { "Identity creation failed: The game's thread did not answer." }, _reports);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);

        broken = false;
        lifecycle.OnEvent(AbortAddManager);
        Run(lifecycle);

        Assert.Equal(2, _reports.Count);
        Assert.Equal(CancelledNothingPending, _reports[1]);
        Assert.Equal(JournalReadStatus.Missing, _journal.Journal.Read().Status);
    }

    [Fact]
    public void OperationThatThrowsWhatTheGameThrew_IsReportedInOneLine()
    {
        CreationWithPendingAlex();
        var thrownByTheGame = new TargetInvocationException(new InvalidOperationException(
            "The manager reference is gone.\n--- BEGIN IL2CPP STACK TRACE ---\n  at FM.UI.GameReference.get_Instance"));
        var lifecycle = Lifecycle(
            new ExistingPersonIdentityCreation(
                _people,
                new BreakableManagerPort(_fm, () => true, thrownByTheGame),
                _journal.Journal,
                compatibility: _compatibility));

        lifecycle.OnEvent(AbortAddManager);
        Run(lifecycle);

        Assert.Equal(new[] { "Identity creation failed: The manager reference is gone." }, _reports);
    }

    [Fact]
    public void CompletionThatThrows_IsReported_AndStopsAsking()
    {
        CreationWithPendingAlex();
        var lifecycle = Lifecycle(
            new ExistingPersonIdentityCreation(
                _people,
                new BreakableManagerPort(_fm, () => true),
                _journal.Journal,
                compatibility: _compatibility));

        lifecycle.OnEvent(AddManager);
        Run(lifecycle);
        _clock.Advance(TimeSpan.FromSeconds(5));
        Run(lifecycle);

        Assert.Equal(new[] { "Identity creation failed: The game's thread did not answer." }, _reports);
    }

    [Fact]
    public void Resume_OfAVerifiedIdentityWhoseOriginalLostHistorySince_DoesNotClaimItIsUnchanged()
    {
        // The live original has a season when it is captured, and has lost it by the resume.
        var played = new[] { new PlayingHistoryEntry("2025/26", "Synthetic Athletic", "Fictional Premier", 20, 5) };
        _people.Put(Alex with { History = PersonHistory.Empty with { Playing = played } });
        var creation = CreationWithPendingAlex();
        _fm.CreateManagerFromAppliedNames(ManagerUid);
        Assert.Equal(IdentityCreationStatus.Verified, creation.CompleteCreation().Status);
        _people.Put(Alex);
        var lifecycle = Lifecycle(creation);

        lifecycle.OnEvent(ContinueGame);
        _clock.Advance(TimeSpan.FromSeconds(2));
        Run(lifecycle);

        Assert.Equal(new[] { "Manager identity verified. The operation is ready for history transfer." }, _reports);
    }

    private ExistingPersonIdentityCreation Creation() =>
        new(_people, _fm, _journal.Journal, compatibility: _compatibility);

    /// <summary>A creation flow that applied Álex in this session: the journal is pending and the original was captured.</summary>
    private ExistingPersonIdentityCreation CreationWithPendingAlex()
    {
        var creation = Creation();
        var applied = creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(Alex));
        Assert.True(applied.Succeeded, applied.Error);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);
        return creation;
    }

    private SelectionLifecycle Lifecycle(ExistingPersonIdentityCreation creation, IBackgroundRunner? worker = null) =>
        new(
            creation,
            worker ?? new InlineRunner(),
            _dispatcher,
            _clock.Read,
            _reports.Add,
            () => _gamesReplaced++);

    /// <summary>One game tick, and the outcome of whatever it started arriving back on the game's thread.</summary>
    private void Run(SelectionLifecycle lifecycle, QueuedRunner? worker = null)
    {
        lifecycle.Tick();
        worker?.RunAll();
        _dispatcher.Pump();
    }

    /// <summary>FM's manager creation behind a read that throws while the switch is on.</summary>
    private sealed class BreakableManagerPort : IManagerCreationPort
    {
        private readonly IManagerCreationPort _inner;
        private readonly Func<bool> _broken;
        private readonly Exception _failure;

        public BreakableManagerPort(IManagerCreationPort inner, Func<bool> broken, Exception? failure = null)
        {
            _inner = inner;
            _broken = broken;
            _failure = failure ?? new TimeoutException("The game's thread did not answer.");
        }

        public PersonaApplyResult ApplyIdentity(PersonRecord person, ManagerPersona plan) =>
            _inner.ApplyIdentity(person, plan);

        public CurrentManagerRead ReadCurrentManager() =>
            _broken() ? throw _failure : _inner.ReadCurrentManager();

        public string? UnsupportedGameReason() => _inner.UnsupportedGameReason();
    }
}
