using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.Operations;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class ExistingPersonIdentityCreationTests : IDisposable
{
    private const int ManagerUid = 2000000005;
    private const int ManagerRecordHint = 509585;
    private const string GameBuild = "27.2.1+2536568";
    private const string NotReady = " The operation is not ready for history transfer.";
    private const string Unchanged = " The original is unchanged." + NotReady;
    private const string Unconfirmed = " The original could not be confirmed unchanged." + NotReady;
    private const string NameMismatch = "The new manager's name does not match the selected person.";
    private const string PronounMismatch = "The new manager's pronouns do not match the selected person.";

    private static readonly PersonRecord Player = TestPeople.Record(
        1001,
        "Álex Sørensen",
        "Sørensen",
        new PersonHistory(
            new[] { new PlayingHistoryEntry("2025/26", "Synthetic Athletic", "Fictional Premier", 20, 5) },
            Array.Empty<NonPlayingHistoryEntry>()),
        details: new PersonDetails(DateOfBirth: "12/3/1998", Nationality: "Danmark", Job: "Player", Club: "Synthetic Athletic"),
        recordHint: 48211);

    private static readonly PersonRecord Staff = TestPeople.Record(
        1003,
        "若林 蓮",
        "蓮",
        new PersonHistory(
            Array.Empty<PlayingHistoryEntry>(),
            new[] { new NonPlayingHistoryEntry("2025 -", "Head of Youth", "Fútbol Ñandú") }),
        details: new PersonDetails(Nationality: "日本", Job: "Head of Youth", Club: "Fútbol Ñandú"),
        recordHint: 48213);

    private static readonly PersonRecord OtherPerson = TestPeople.Record(1002, "Mia O'Neil", "O'Neil", recordHint: 48212);

    private static readonly PersonRecord Woman = TestPeople.Record(
        1004,
        "Ada Okafor",
        "Okafor",
        details: new PersonDetails(DateOfBirth: "12/3/1988", Nationality: "Nigeria", IsFemale: true),
        recordHint: 48214);

    private static readonly PersonRecord Retired = TestPeople.Record(
        1007,
        "Søren Ærø Ødegård",
        "Ærø Ødegård",
        new PersonHistory(
            new[] { new PlayingHistoryEntry("2009/10", "Fictional United", "Fictional First", 31, 2) },
            new[] { new NonPlayingHistoryEntry("2015 - 2019", "Coach", "Fictional United") }),
        new PersonTraits(false, false, false, true),
        recordHint: 48217);

    private static readonly PersonRecord SameNameAsPlayer = TestPeople.Record(
        1008,
        "Álex Sørensen",
        "Sørensen",
        details: new PersonDetails(Job: "Scout", Club: "Fictional United"),
        recordHint: 48218);

    private readonly string _directory;
    private readonly string _journalPath;
    private readonly OperationJournal _journal;
    private readonly FakePersonProfilePort _people = new();
    private readonly FakeManagerCreationPort _fm = new();
    private readonly FakeCompatibilityGuard _compatibility = new() { GameBuild = GameBuild };
    private readonly DateTimeOffset _now = new(2026, 12, 31, 9, 0, 0, TimeSpan.Zero);
    private readonly ExistingPersonIdentityCreation _creation;

    public ExistingPersonIdentityCreationTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "FmManagerRpTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _journalPath = Path.Combine(_directory, "identity-operation.json");
        _journal = new OperationJournal(_journalPath);
        foreach (var person in new[] { Player, Staff, OtherPerson, Woman, Retired, SameNameAsPlayer })
        {
            _people.Put(person);
        }

        _creation = NewService();
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    // ---- Apply ----

    [Fact]
    public void Apply_ConfirmedSelection_JournalsTheOriginalBeforeFillingInTheNames()
    {
        OperationState? journaledWhenFmWasWritten = null;
        _fm.BeforeApply = () => journaledWhenFmWasWritten = _journal.Read().Record?.State;

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Applied, outcome.Status);
        Assert.True(outcome.Succeeded);
        Assert.Null(outcome.Error);
        Assert.Equal(("Álex", "Sørensen"), (outcome.Persona!.FirstName, outcome.Persona.SecondName));
        Assert.Equal(OperationState.IdentityPending, journaledWhenFmWasWritten);
        var applied = Assert.Single(_fm.Applied);
        Assert.Same(Player, applied.Person);
        Assert.Same(outcome.Persona, applied.Plan);
        var expected = new OperationRecord(
            OperationJournal.CurrentVersion,
            GameBuild,
            1001,
            null,
            OperationState.IdentityPending,
            _now,
            _now,
            null,
            OriginalRecordHint: 48211);
        Assert.Equal(expected, outcome.Operation);
        Assert.Equal(expected, _journal.Read().Record);
        Assert.Equal(new (int, int?)[] { (1001, 48211) }, _people.Reads);
    }

    [Fact]
    public void Apply_PlansThePersonaFromTheLivePerson_AndNamesWhatIsLeftToTheUser()
    {
        var live = Player with
        {
            Details = new PersonDetails(
                DateOfBirth: "12/3/1998",
                Nationality: "Danmark",
                SecondNationality: "España",
                CityOfBirth: "Århus",
                IsFemale: true),
        };
        _people.Put(live);

        var outcome = _creation.Apply(Select(Player));

        Assert.True(outcome.Succeeded);
        var plan = _fm.Applied[0].Plan;
        Assert.True(plan.IsFemale);
        Assert.True(plan.FillsDateOfBirth);
        Assert.Equal(
            new[] { PersonaField.Nationality, PersonaField.SecondNationality, PersonaField.CityOfBirth },
            plan.LeftToUser);
        Assert.Equal(new[] { "Nationality", "Second nationality", "City of birth" }, outcome.UnfilledFields);
    }

    [Fact]
    public void Apply_PersonWithoutPronounsOrDate_LeavesThemToTheUserToo()
    {
        var outcome = _creation.Apply(Select(OtherPerson));

        Assert.True(outcome.Succeeded);
        var plan = _fm.Applied[0].Plan;
        Assert.Null(plan.IsFemale);
        Assert.False(plan.FillsDateOfBirth);
        Assert.Equal(new[] { "Pronouns", "Date of birth", "Nationality", "City of birth" }, outcome.UnfilledFields);
    }

    [Fact]
    public void Apply_AddsThePlannedFieldsFmDidNotTake_ToWhatIsLeftToTheUser_InTheOrderOfFmsScreens()
    {
        _people.Put(Player with { Details = Player.Details! with { IsFemale = false } });
        _fm.ApplyResult = PersonaApplyResult.Applied(new[] { PersonaField.DateOfBirth, PersonaField.Pronouns });

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Applied, outcome.Status);
        Assert.Equal(new[] { "Pronouns", "Date of birth", "Nationality", "City of birth" }, outcome.UnfilledFields);
        Assert.Equal(OperationState.IdentityPending, _journal.Read().Record!.State);
    }

    [Fact]
    public void Apply_UsesTheLiveRecordAndItsHintInsteadOfThePreviewedOne()
    {
        var live = Player with
        {
            Details = new PersonDetails(Job: "Player", Club: "Fictional United"),
            RecordHint = 4711,
        };
        _people.Put(live);

        var outcome = _creation.Apply(Select(Player));

        Assert.True(outcome.Succeeded);
        Assert.Same(live, _fm.Applied[0].Person);
        Assert.Equal(4711, outcome.Operation!.OriginalRecordHint);
        Assert.Equal(new (int, int?)[] { (1001, 48211) }, _people.Reads);
    }

    [Fact]
    public void Apply_LiveRecordWithoutHint_KeepsTheHintOfTheSelection()
    {
        _people.Put(Player with { RecordHint = null });

        var outcome = _creation.Apply(Select(Player));

        Assert.True(outcome.Succeeded);
        Assert.Equal(48211, outcome.Operation!.OriginalRecordHint);
    }

    [Theory]
    [InlineData("Søren Ærø Ødegård", "Ærø Ødegård", "Søren", "Ærø Ødegård")]
    [InlineData("若林 蓮", "蓮", "若林", "蓮")]
    [InlineData("Jose\u0301 Mu\u0308ller", "Mu\u0308ller", "Jose\u0301", "Mu\u0308ller")]
    [InlineData("손 흥민", "손", "흥민", "손")]
    public void Apply_UnicodeNames_AreHandedToFmWithoutLoss(
        string name,
        string surname,
        string expectedFirstName,
        string expectedSecondName)
    {
        var person = TestPeople.Record(1050, name, surname);
        _people.Put(person);

        var outcome = _creation.Apply(Select(person));

        Assert.True(outcome.Succeeded);
        Assert.Equal((expectedFirstName, expectedSecondName), (_fm.Applied[0].Plan.FirstName, _fm.Applied[0].Plan.SecondName));
        Assert.Equal(name, _fm.Applied[0].Person.Identity.Name);
    }

    [Fact]
    public void Apply_PersonFmShowsSurnameFirst_IsVerifiedInWhicheverOrderFmNamesTheManager()
    {
        var person = TestPeople.Record(1050, "Son Heung-Min", "Son", recordHint: 48250);
        _people.Put(person);

        Assert.True(_creation.Apply(Select(person)).Succeeded);
        Assert.Equal(("Heung-Min", "Son"), (_fm.Applied[0].Plan.FirstName, _fm.Applied[0].Plan.SecondName));

        // FM orders a manager's display name by its own rules.
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "Son Heung-Min", "Son"), ManagerRecordHint);
        Assert.Equal(IdentityCreationStatus.Verified, _creation.CompleteCreation().Status);
    }

    [Fact]
    public void Apply_PersonWhoseNamesCannotBeSplit_IsRejectedBeforeAnyChange()
    {
        var person = TestPeople.Record(1051, "Pelé", "Nascimento");
        _people.Put(person);

        var outcome = _creation.Apply(Select(person));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Equal("FM's names for this person cannot be split into a first and a second name.", outcome.Error);
        Assert.Empty(_fm.Applied);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void Apply_WithoutAConfirmedSelection_IsRejectedBeforeAnything()
    {
        var cancelled = _creation.Apply(ExistingPersonSelectionResult.Cancelled());
        var confirmedWithoutPerson = _creation.Apply(new ExistingPersonSelectionResult(true, null));
        var unconfirmedWithPerson = _creation.Apply(new ExistingPersonSelectionResult(false, Player));

        foreach (var outcome in new[] { cancelled, confirmedWithoutPerson, unconfirmedWithPerson })
        {
            Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
            Assert.Equal("No existing person was selected.", outcome.Error);
        }

        AssertNothingStarted();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Apply_SelectionWithoutUsableUid_IsRejectedBeforeAnything(int uid)
    {
        var malformed = Player with { Identity = Player.Identity with { Uid = uid } };

        var outcome = _creation.Apply(Select(malformed));
        var withoutIdentity = _creation.Apply(Select(Player with { Identity = null! }));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Equal("The selected person identity is missing or its UID is not positive.", outcome.Error);
        Assert.Equal(outcome.Error, withoutIdentity.Error);
        AssertNothingStarted();
    }

    [Fact]
    public void Apply_UnsupportedGameBuild_IsRejectedBeforeAnyLiveReadOrJournal()
    {
        _compatibility.Error = "FM build 27.3.0 is not supported.";

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Equal("FM build 27.3.0 is not supported.", outcome.Error);
        AssertNothingStarted();
        Assert.Equal(0, _fm.CurrentManagerReads);
        Assert.Equal(0, _fm.GameKindReads);
    }

    [Fact]
    public void Apply_InAGameTheSelectionDoesNotSupport_IsRejectedBeforeAnythingIsReadOrWritten()
    {
        _fm.GameKind = GameKindRead.NetworkGame();

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Equal("Existing-person selection is not available in network games.", outcome.Error);
        AssertNothingStarted();
        Assert.Equal(0, _fm.CurrentManagerReads);
    }

    [Fact]
    public void Apply_InAGameWhoseKindCannotBeRead_IsRejectedWithTheReason()
    {
        _fm.GameKind = GameKindRead.Unreadable("FM did not answer in time.");

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Equal("The kind of game could not be read: FM did not answer in time.", outcome.Error);
        AssertNothingStarted();
        Assert.Equal(0, _fm.CurrentManagerReads);
    }

    [Fact]
    public void Apply_InACareerThatAlreadyHasAManager_IsRejectedBeforeAnythingIsReadOrWritten()
    {
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "Jo Bloggs", "Bloggs"), ManagerRecordHint);

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Equal(
            "Existing-person selection is only available while the first manager of a new career is created.",
            outcome.Error);
        AssertNothingStarted();
    }

    [Fact]
    public void Apply_BeforeTheCareersDatabaseIsLoaded_IsRejectedBeforeAnythingIsReadOrWritten()
    {
        _fm.CurrentManager = CurrentManagerRead.NoGame();

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Equal("Existing-person selection needs the career's database to be loaded first.", outcome.Error);
        AssertNothingStarted();
    }

    [Fact]
    public void Apply_WhenTheCareersManagerCannotBeRead_FailsBeforeAnythingIsReadOrWritten()
    {
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer 'GameCurrentManager'.");

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Failed, outcome.Status);
        Assert.Equal("Safe continuation is unavailable: FM did not answer 'GameCurrentManager'.", outcome.Error);
        AssertNothingStarted();
    }

    [Fact]
    public void Apply_AsksWhatKindOfGameRuns_ThenWhoTheManagerIs_BeforeItReadsTheJournalOrThePerson()
    {
        File.WriteAllText(_journalPath, "not json");

        var unreadableJournal = _creation.Apply(Select(Player));
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "Jo Bloggs", "Bloggs"), ManagerRecordHint);
        var managerExists = _creation.Apply(Select(Player));
        _fm.GameKind = GameKindRead.FantasyDraft();
        var unsupportedGame = _creation.Apply(Select(Player));

        Assert.StartsWith("Safe continuation is unavailable: ", unreadableJournal.Error, StringComparison.Ordinal);
        Assert.Equal(
            "Existing-person selection is only available while the first manager of a new career is created.",
            managerExists.Error);
        Assert.Equal("Existing-person selection is not available in fantasy draft games.", unsupportedGame.Error);
        Assert.Equal(2, _fm.CurrentManagerReads);
        Assert.Empty(_people.Reads);
    }

    [Fact]
    public void Apply_WithoutCompatibilityGuard_FailsClosed()
    {
        var unguarded = new ExistingPersonIdentityCreation(_people, _fm, _journal);

        var outcome = unguarded.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Equal("The existing-person operation is not supported by the running game build.", outcome.Error);
        AssertNothingStarted();
    }

    [Fact]
    public void Apply_WithoutAKnownGameBuild_IsRejectedBeforeAnyChange()
    {
        _compatibility.GameBuild = " ";

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Equal("A game build is required before starting an operation.", outcome.Error);
        Assert.Empty(_fm.Applied);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void Apply_PersonNoLongerInTheLiveCareer_IsRejectedBeforeAnyChange()
    {
        _people.Remove(1001);

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Equal(
            "The selected person no longer resolves in the live new-career source: Person 1001 is not in this career.",
            outcome.Error);
        Assert.Empty(_fm.Applied);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void Apply_PersonUnreadableLive_IsRejectedBeforeAnyChange()
    {
        _people.ReadFailure = "FM did not answer 'UniqueId'.";

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Contains("FM did not answer 'UniqueId'.", outcome.Error, StringComparison.Ordinal);
        Assert.Empty(_fm.Applied);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void Apply_PersonChangedOrNoLongerEligibleLive_IsRejectedBeforeAnyChange()
    {
        _people.Put(Player with { Identity = Player.Identity with { Name = "Álex Sorensen", Surname = "Sorensen" } });
        var changed = _creation.Apply(Select(Player));
        _people.Put(Player with { Traits = new PersonTraits(false, false, true, false) });
        var humanManaged = _creation.Apply(Select(Player));
        _people.Put(Player with { History = null });
        var unreadHistory = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Rejected, changed.Status);
        Assert.Equal(
            "The selected person changed in the live new-career source. Review the selection again.",
            changed.Error);
        Assert.Equal("Human-managed people cannot be selected.", humanManaged.Error);
        Assert.Equal("The person's history is unreadable.", unreadHistory.Error);
        Assert.Empty(_fm.Applied);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void Apply_SameNameAsAnotherPerson_CapturesTheSelectedUid()
    {
        var outcome = _creation.Apply(Select(SameNameAsPlayer));

        Assert.True(outcome.Succeeded);
        Assert.Equal(1008, outcome.Operation!.OriginalUid);
        Assert.Same(SameNameAsPlayer, _fm.Applied[0].Person);
        Assert.Equal(new (int, int?)[] { (1008, 48218) }, _people.Reads);
    }

    [Fact]
    public void Apply_JournalCannotBeWritten_DoesNotTouchManagerCreation()
    {
        BlockJournalWrites();

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Failed, outcome.Status);
        Assert.StartsWith("Safe continuation is unavailable: The journal could not be written:", outcome.Error, StringComparison.Ordinal);
        Assert.Empty(_fm.Applied);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"version\":1,\"gameBuild\":\"27.1\",\"originalUid\":100,\"state\":\"IdentityPending\","
        + "\"createdAtUtc\":\"2026-12-30T12:00:00+00:00\",\"updatedAtUtc\":\"2026-12-30T12:00:00+00:00\"}")]
    public void Apply_UnreadableJournal_FailsWithoutWritingAnything(string journalContents)
    {
        File.WriteAllText(_journalPath, journalContents);

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Failed, outcome.Status);
        Assert.StartsWith("Safe continuation is unavailable: ", outcome.Error, StringComparison.Ordinal);
        Assert.Equal(journalContents, File.ReadAllText(_journalPath));
        Assert.Empty(_fm.Applied);
        Assert.Empty(_people.Reads);
    }

    [Fact]
    public void Apply_FmDoesNotAcceptTheIdentity_AbandonsAndClearsTheJournal()
    {
        _fm.ApplyResult = PersonaApplyResult.Failed("FM's manager creation is not open.", formUnchanged: true);

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Equal("FM's manager creation is not open.", outcome.Error);
        Assert.Equal(OperationState.Abandoned, outcome.Operation!.State);
        Assert.Equal(1001, outcome.Operation.OriginalUid);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
        Assert.Single(_fm.Applied);
    }

    [Fact]
    public void Apply_SecondSelectionThatFmRefuses_KeepsTheFirst_WhenTheFormHoldsWhatItHeld()
    {
        // The form still shows the first selection's names, so the user finishes creation with them.
        var first = _creation.Apply(Select(Staff)).Operation;
        var journalAfterTheFirst = File.ReadAllText(_journalPath);
        _fm.ApplyResult = PersonaApplyResult.Failed(
            "FM did not take the selected names: The second-name box was not found. The name fields hold what they held before.",
            formUnchanged: true);

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Failed, outcome.Status);
        Assert.Equal(
            "FM did not take the selected names: The second-name box was not found. The name fields hold what they held before. "
            + "The earlier selection of 若林 蓮 is still in place.",
            outcome.Error);
        Assert.Equal(first, outcome.Operation);
        Assert.Equal(journalAfterTheFirst, File.ReadAllText(_journalPath));

        // The first selection is verified as if the second had never been tried, its original still captured.
        _fm.ApplyResult = PersonaApplyResult.Applied(Array.Empty<PersonaField>());
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "若林 蓮", "蓮"), ManagerRecordHint);
        var completed = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Verified, completed.Status);
        Assert.Equal(1003, completed.Record!.OriginalUid);
        Assert.True(completed.OriginalUnchanged);
    }

    [Fact]
    public void Apply_SecondSelectionThatFmRefuses_AbandonsBoth_WhenTheFormCouldNotBePutBack()
    {
        Assert.True(_creation.Apply(Select(Staff)).Succeeded);
        _fm.ApplyResult = PersonaApplyResult.Failed(
            "FM did not take the selected names: boom The name fields could not be put back either (boom); check both before continuing.",
            formUnchanged: false);

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Failed, outcome.Status);
        Assert.DoesNotContain("still in place", outcome.Error, StringComparison.Ordinal);
        Assert.Equal(OperationState.Abandoned, outcome.Operation!.State);
        Assert.Equal(1001, outcome.Operation.OriginalUid);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void Apply_SelectionThatFmRefuses_DoesNotBringBackAPendingOperationOfAnEarlierRun()
    {
        Assert.True(_creation.Apply(Select(Staff)).Succeeded);
        var restarted = RestartedService();
        _fm.ApplyResult = PersonaApplyResult.Failed("FM's manager creation is not open.", formUnchanged: true);

        var outcome = restarted.Apply(Select(Player));

        // What the form holds is not that operation's: this run never filled it in.
        Assert.Equal(SelectionApplyStatus.Failed, outcome.Status);
        Assert.Equal("FM's manager creation is not open.", outcome.Error);
        Assert.Equal(OperationState.Abandoned, outcome.Operation!.State);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void Apply_SecondSelectionThatFmRefuses_AbandonsBoth_WhenTheFirstCannotBeJournaledAgain()
    {
        Assert.True(_creation.Apply(Select(Staff)).Succeeded);
        _fm.ApplyResult = PersonaApplyResult.Failed("FM's manager creation is not open.", formUnchanged: true);
        _fm.BeforeApply = BlockJournalWrites;

        var outcome = _creation.Apply(Select(Player));
        UnblockJournalWrites();

        Assert.Equal(SelectionApplyStatus.Failed, outcome.Status);
        Assert.Equal("FM's manager creation is not open.", outcome.Error);
        Assert.Equal(OperationState.Abandoned, outcome.Operation!.State);
        Assert.Equal(1001, outcome.Operation.OriginalUid);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Theory]
    [InlineData(OperationState.IdentityVerificationFailed, null)]
    [InlineData(OperationState.IdentityVerificationFailed, ManagerUid)]
    [InlineData(OperationState.Abandoned, null)]
    public void Apply_EarlierOperationThatEndedWithoutAManagerToContinue_IsSuperseded(OperationState earlierState, int? earlierManagerUid)
    {
        SeedJournal(earlierState, originalUid: 1003, newManagerUid: earlierManagerUid, outcome: "Ended earlier.");

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Applied, outcome.Status);
        var journaled = _journal.Read().Record!;
        Assert.Equal(OperationState.IdentityPending, journaled.State);
        Assert.Equal(1001, journaled.OriginalUid);
        Assert.Null(journaled.NewManagerUid);
        Assert.Null(journaled.Outcome);
        Assert.Single(_fm.Applied);
        Assert.Equal(1, _fm.CurrentManagerReads);
    }

    [Fact]
    public void Apply_EarlierPendingOperationWithoutAManager_IsSuperseded_AndTheManagerIsReadOnce()
    {
        Assert.True(_creation.Apply(Select(Staff)).Succeeded);
        var readsBefore = _fm.CurrentManagerReads;

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Applied, outcome.Status);
        Assert.Equal(1001, _journal.Read().Record!.OriginalUid);
        Assert.Equal(OperationState.IdentityPending, _journal.Read().Record!.State);
        Assert.Equal(2, _fm.Applied.Count);
        Assert.Same(Player, _fm.Applied[1].Person);
        Assert.Equal(readsBefore + 1, _fm.CurrentManagerReads);
    }

    [Theory]
    [InlineData(CurrentManagerStatus.Read, "Existing-person selection is only available while the first manager of a new career is created.")]
    [InlineData(CurrentManagerStatus.NoGame, "Existing-person selection needs the career's database to be loaded first.")]
    public void Apply_EarlierPendingOperation_InACareerThatIsNotAtItsFirstManager_IsRejectedWithoutWriting(
        CurrentManagerStatus status,
        string expected)
    {
        Assert.True(_creation.Apply(Select(Staff)).Succeeded);
        _fm.CreateManagerFromAppliedNames(ManagerUid);
        _fm.CurrentManager = _fm.CurrentManager with { Status = status };
        var journalBefore = File.ReadAllText(_journalPath);
        _people.Reads.Clear();

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Equal(expected, outcome.Error);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
        Assert.Single(_fm.Applied);
        Assert.Empty(_people.Reads);
    }

    [Fact]
    public void Apply_EarlierPendingOperationWithUnreadableManager_FailsAndLeavesTheJournal()
    {
        Assert.True(_creation.Apply(Select(Staff)).Succeeded);
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer 'GameCurrentManager'.");
        var journalBefore = File.ReadAllText(_journalPath);

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Failed, outcome.Status);
        Assert.Equal("Safe continuation is unavailable: FM did not answer 'GameCurrentManager'.", outcome.Error);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
        Assert.Single(_fm.Applied);
    }

    [Theory]
    [InlineData(OperationState.IdentityVerified)]
    [InlineData(OperationState.HistoryPending)]
    [InlineData(OperationState.HistoryVerified)]
    [InlineData(OperationState.HistoryVerificationFailed)]
    [InlineData(OperationState.RetirementPending)]
    public void Apply_EarlierOperationThatLaterStepsStillNeed_IsRejectedWithoutWriting(OperationState earlierState)
    {
        SeedJournal(earlierState, originalUid: 1003, newManagerUid: ManagerUid);
        var journalBefore = File.ReadAllText(_journalPath);

        var outcome = _creation.Apply(Select(Player));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Equal(
            "An existing-person operation for person 1003 is still in progress in another career. "
            + "It must finish before a new one can start.",
            outcome.Error);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
        Assert.Empty(_fm.Applied);
        Assert.Empty(_people.Reads);
    }

    // ---- CompleteCreation ----

    [Theory]
    [InlineData(1001)]
    [InlineData(1003)]
    [InlineData(1002)]
    [InlineData(1007)]
    public void CompleteCreation_PlayerStaffOtherAndRetiredPerson_VerifiesADistinctManagerWithTheSelectedIdentity(int uid)
    {
        var original = _people.ReadPerson(uid, null).Value!;
        _people.Reads.Clear();
        ApplyAndLetFmCreateTheManager(original);

        var outcome = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
        Assert.True(outcome.Succeeded);
        Assert.Null(outcome.Error);
        Assert.Equal(ManagerUid, outcome.ManagerUid);
        Assert.NotEqual(uid, outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        var record = outcome.Record!;
        Assert.Equal(OperationState.IdentityVerified, record.State);
        Assert.Equal(uid, record.OriginalUid);
        Assert.Equal(ManagerUid, record.NewManagerUid);
        Assert.Equal(original.RecordHint, record.OriginalRecordHint);
        Assert.Equal(ManagerRecordHint, record.NewManagerRecordHint);
        Assert.Equal(GameBuild, record.GameBuild);
        Assert.Null(record.Outcome);
        Assert.Equal(record, _journal.Read().Record);
        Assert.Single(_fm.Applied);
        Assert.Equal(new (int, int?)[] { (uid, original.RecordHint), (uid, original.RecordHint) }, _people.Reads);
        Assert.Equal(original.Traits!.IsRetired, _people.ReadPerson(uid, null).Value!.Traits!.IsRetired);
    }

    [Fact]
    public void CompleteCreation_SameNameAsAnotherPerson_VerifiesAgainstTheSelectedUid()
    {
        ApplyAndLetFmCreateTheManager(SameNameAsPlayer);
        _people.Reads.Clear();
        _people.Put(Player with { History = PersonHistory.Empty });

        var outcome = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
        Assert.Equal(1008, outcome.Record!.OriginalUid);
        Assert.Equal(ManagerUid, outcome.Record.NewManagerUid);
        Assert.Equal(new (int, int?)[] { (1008, 48218) }, _people.Reads);
    }

    [Theory]
    [InlineData(CurrentManagerStatus.NoManager)]
    [InlineData(CurrentManagerStatus.NoGame)]
    public void CompleteCreation_BeforeFmCreatedTheManager_AwaitsItAndKeepsThePendingJournal(CurrentManagerStatus status)
    {
        var pending = _creation.Apply(Select(Player)).Operation;
        _fm.CurrentManager = new CurrentManagerRead(status, null, null, null);
        var journalBefore = File.ReadAllText(_journalPath);

        var waiting = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.AwaitingManager, waiting.Status);
        Assert.False(waiting.Succeeded);
        Assert.Equal("FM has not created the manager yet.", waiting.Error);
        Assert.Equal(pending, waiting.Record);
        Assert.Null(waiting.ManagerUid);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));

        _fm.CreateManagerFromAppliedNames(ManagerUid, ManagerRecordHint);
        var created = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Verified, created.Status);
        Assert.Equal(OperationState.IdentityVerified, _journal.Read().Record!.State);
    }

    [Fact]
    public void CompleteCreation_ManagerUnreadable_DecidesNothingAndKeepsThePendingJournal()
    {
        ApplyAndLetFmCreateTheManager(Player);
        var created = _fm.CurrentManager;
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer 'GameCurrentManager'.");
        var journalBefore = File.ReadAllText(_journalPath);

        var outcome = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Unreadable, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Equal("FM did not answer 'GameCurrentManager'.", outcome.Error);
        Assert.Equal(OperationState.IdentityPending, outcome.Record!.State);
        Assert.False(outcome.OriginalUnchanged);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));

        _fm.CurrentManager = created;
        Assert.Equal(IdentityCreationStatus.Verified, _creation.CompleteCreation().Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void CompleteCreation_ManagerReadWithoutUsableUid_DecidesNothingAndKeepsThePendingJournal(int managerUid)
    {
        ApplyAndLetFmCreateTheManager(Player);
        _fm.CreateManagerFromAppliedNames(managerUid);
        var journalBefore = File.ReadAllText(_journalPath);

        var invalidUid = _creation.CompleteCreation();
        _fm.CurrentManager = new CurrentManagerRead(CurrentManagerStatus.Read, null, null, null);
        var withoutManager = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Unreadable, invalidUid.Status);
        Assert.Equal("The career's manager could not be read.", invalidUid.Error);
        Assert.Equal(IdentityCreationStatus.Unreadable, withoutManager.Status);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
    }

    [Fact]
    public void CompleteCreation_ManagerUidEqualsTheOriginal_FailsClosedAndMarksTheOperationFailed()
    {
        ApplyAndLetFmCreateTheManager(Player);
        _fm.CreateManagerFromAppliedNames(1001);

        var outcome = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Equal("The created manager UID equals the original person UID." + Unchanged, outcome.Error);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Null(outcome.ManagerUid);
        var journaled = _journal.Read().Record!;
        Assert.Equal(OperationState.IdentityVerificationFailed, journaled.State);
        Assert.Null(journaled.NewManagerUid);
        Assert.Equal("The created manager UID equals the original person UID.", journaled.Outcome);
        Assert.Equal(journaled, outcome.Record);
    }

    [Fact]
    public void CompleteCreation_ManagerNameDiffersFromTheSelectedPerson_MarksTheOperationFailed()
    {
        ApplyAndLetFmCreateTheManager(Player);
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "Alex Sorensen", "Sorensen"), ManagerRecordHint);

        var outcome = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.Equal(NameMismatch + Unchanged, outcome.Error);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(ManagerUid, outcome.ManagerUid);
        var journaled = _journal.Read().Record!;
        Assert.Equal(OperationState.IdentityVerificationFailed, journaled.State);
        Assert.Equal(ManagerUid, journaled.NewManagerUid);
        Assert.Equal(NameMismatch, journaled.Outcome);
        Assert.False(new OperationStateMachine().BeginHistory(journaled).Succeeded);
    }

    [Fact]
    public void CompleteCreation_ManagerPronounsDifferFromTheSelectedPerson_MarksTheOperationFailed()
    {
        // The user changed the pronouns that were filled in.
        ApplyAndLetFmCreateTheManager(Woman);
        _fm.CurrentManager = _fm.CurrentManager with { IsFemale = false };

        var outcome = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.Equal(PronounMismatch + Unchanged, outcome.Error);
        Assert.Equal(ManagerUid, outcome.ManagerUid);
        var journaled = _journal.Read().Record!;
        Assert.Equal(OperationState.IdentityVerificationFailed, journaled.State);
        Assert.Equal(ManagerUid, journaled.NewManagerUid);
        Assert.Equal(PronounMismatch, journaled.Outcome);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void CompleteCreation_ManagerPronounsThatAgreeOrAreUnknown_Verify(bool? managerIsFemale)
    {
        ApplyAndLetFmCreateTheManager(Woman);
        _fm.CurrentManager = _fm.CurrentManager with { IsFemale = managerIsFemale };

        var outcome = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
    }

    [Fact]
    public void CompleteCreation_SelectedPersonWhosePronounsAreUnknown_VerifiesWhateverTheManagersAre()
    {
        ApplyAndLetFmCreateTheManager(OtherPerson);
        _fm.CurrentManager = _fm.CurrentManager with { IsFemale = true };

        var outcome = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
    }

    [Fact]
    public void CompleteCreation_PendingFromAnEarlierRun_AndAManagerWithOtherPronouns_AbandonsAndClearsTheJournal()
    {
        ApplyAndLetFmCreateTheManager(Woman);
        _fm.CurrentManager = _fm.CurrentManager with { IsFemale = false };

        var outcome = RestartedService().CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Abandoned, outcome.Status);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void CompleteCreation_PendingFromAnEarlierRun_AndAManagerThatIsNotTheSelections_AbandonsAndClearsTheJournal()
    {
        // FM closed before the manager was created; in the next run the user creates a manager by hand.
        Assert.True(_creation.Apply(Select(Player)).Succeeded);
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "Jo Bloggs", "Bloggs"), ManagerRecordHint);

        var outcome = RestartedService().CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Abandoned, outcome.Status);
        Assert.Null(outcome.Error);
        Assert.Null(outcome.ManagerUid);
        Assert.False(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.Abandoned, outcome.Record!.State);
        Assert.Equal(1001, outcome.Record.OriginalUid);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void CompleteCreation_PendingFromAnEarlierRun_WhenTheCareerDoesNotHoldTheOriginal_AbandonsAndClearsTheJournal()
    {
        ApplyAndLetFmCreateTheManager(Player);
        _people.Remove(1001);

        var outcome = RestartedService().CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Abandoned, outcome.Status);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void CompleteCreation_PendingFromAnEarlierRun_WhoseManagerCarriesTheIdentity_VerifiesIt()
    {
        ApplyAndLetFmCreateTheManager(Player);

        var outcome = RestartedService().CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
        Assert.Equal(ManagerUid, outcome.ManagerUid);
        Assert.Equal(OperationState.IdentityVerified, _journal.Read().Record!.State);
    }

    [Fact]
    public void CompleteCreation_PendingFromAnEarlierRun_WithUnreadableOriginal_DecidesNothingAndKeepsTheJournal()
    {
        ApplyAndLetFmCreateTheManager(Player);
        var journalBefore = File.ReadAllText(_journalPath);
        _people.ReadFailure = "FM did not answer 'UniqueId'.";

        var outcome = RestartedService().CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Unreadable, outcome.Status);
        Assert.Equal("FM did not answer 'UniqueId'.", outcome.Error);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
    }

    [Fact]
    public void CompleteCreation_OriginalChangedSinceItWasCaptured_MarksTheOperationFailed()
    {
        ApplyAndLetFmCreateTheManager(Player);
        _people.Put(Player with { History = PersonHistory.Empty });

        var outcome = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.Equal("The original person changed during manager creation." + Unconfirmed, outcome.Error);
        Assert.False(outcome.OriginalUnchanged);
        var journaled = _journal.Read().Record!;
        Assert.Equal(OperationState.IdentityVerificationFailed, journaled.State);
        Assert.Equal(ManagerUid, journaled.NewManagerUid);
        Assert.Equal("The original person changed during manager creation.", journaled.Outcome);
    }

    [Fact]
    public void CompleteCreation_OriginalThatGainedHistoryRowsSinceItWasCaptured_IsUnchanged_AndVerifies()
    {
        // The capture is taken before the career starts; FM may then add the current season's row.
        ApplyAndLetFmCreateTheManager(Player);
        var newSeason = new PlayingHistoryEntry("2026/27", "Synthetic Athletic", "Fictional Premier", 0, 0);
        _people.Put(Player with
        {
            History = Player.History! with
            {
                Playing = Player.History.Playing.Prepend(newSeason).ToArray(),
                NonPlaying = new[] { new NonPlayingHistoryEntry("2026 -", "Player/Coach", "Synthetic Athletic") },
            },
        });

        var outcome = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.IdentityVerified, _journal.Read().Record!.State);
    }

    [Fact]
    public void CompleteCreation_OriginalsDisplayDetailsReadDifferently_IsStillTheSameOriginal()
    {
        // FM answers a person's job and club text in the context of the human manager, so the same
        // untouched person can read differently once a manager exists.
        ApplyAndLetFmCreateTheManager(Player);
        _people.Put(Player with { Details = new PersonDetails(Job: "Player (as the new manager sees it)") });

        var outcome = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
        Assert.True(outcome.OriginalUnchanged);
    }

    [Fact]
    public void CompleteCreation_OriginalMovedToAnotherRecord_IsStillTheSameOriginal()
    {
        ApplyAndLetFmCreateTheManager(Player);
        _people.Put(Player with { RecordHint = 77 });

        var outcome = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
        Assert.True(outcome.OriginalUnchanged);
    }

    [Fact]
    public void CompleteCreation_OriginalUnreadable_DecidesNothing_AndAnAbsentOriginalFails_BothKeepingThePendingJournal()
    {
        ApplyAndLetFmCreateTheManager(Player);
        var journalBefore = File.ReadAllText(_journalPath);
        _people.ReadFailure = "FM did not answer 'UniqueId'.";

        var unreadable = _creation.CompleteCreation();
        _people.ReadFailure = null;
        _people.Remove(1001);
        var absent = _creation.CompleteCreation();

        // A read that failed says nothing; a read that worked and found nobody is an answer.
        Assert.Equal(IdentityCreationStatus.Unreadable, unreadable.Status);
        Assert.Equal("FM did not answer 'UniqueId'.", unreadable.Error);
        Assert.False(unreadable.OriginalUnchanged);
        Assert.Equal(ManagerUid, unreadable.ManagerUid);
        Assert.Equal(IdentityCreationStatus.Failed, absent.Status);
        Assert.Equal("Person 1001 is not in this career.", absent.Error);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));

        _people.Put(Player);
        Assert.Equal(IdentityCreationStatus.Verified, _creation.CompleteCreation().Status);
    }

    [Fact]
    public void CompleteCreation_OutcomeCannotBeJournaled_ReportsNoSuccessAndKeepsThePendingJournal()
    {
        var pending = ApplyAndLetFmCreateTheManager(Player);
        BlockJournalWrites();

        var outcome = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.StartsWith("The operation outcome could not be recorded:", outcome.Error, StringComparison.Ordinal);
        Assert.Equal(pending, outcome.Record);
        Assert.Equal(pending, _journal.Read().Record);

        UnblockJournalWrites();
        Assert.Equal(IdentityCreationStatus.Verified, _creation.CompleteCreation().Status);
    }

    [Fact]
    public void CompleteCreation_UnsupportedGameBuild_FailsBeforeAnyLiveReadAndKeepsThePendingJournal()
    {
        ApplyAndLetFmCreateTheManager(Player);
        var journalBefore = File.ReadAllText(_journalPath);
        var readsBefore = _fm.CurrentManagerReads;
        _people.Reads.Clear();
        _compatibility.Error = "FM build 27.3.0 is not supported.";

        var outcome = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.Equal("FM build 27.3.0 is not supported.", outcome.Error);
        Assert.Equal(OperationState.IdentityPending, outcome.Record!.State);
        Assert.Equal(readsBefore, _fm.CurrentManagerReads);
        Assert.Empty(_people.Reads);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));

        _compatibility.Error = null;
        Assert.Equal(IdentityCreationStatus.Verified, _creation.CompleteCreation().Status);
    }

    [Fact]
    public void CompleteCreation_WithoutAPendingOperation_DoesNothing()
    {
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "Jo Bloggs", "Bloggs"), 1);

        var withoutJournal = _creation.CompleteCreation();
        SeedJournal(OperationState.IdentityVerified, originalUid: 1003, newManagerUid: 2000000001);
        var journalBefore = File.ReadAllText(_journalPath);
        var withVerifiedJournal = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.None, withoutJournal.Status);
        Assert.Equal(IdentityCreationStatus.None, withVerifiedJournal.Status);
        Assert.Null(withVerifiedJournal.Error);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
        Assert.Equal(0, _fm.CurrentManagerReads);
        Assert.Empty(_people.Reads);
    }

    [Fact]
    public void CompleteCreation_UnreadableJournal_FailsWithoutLiveReads()
    {
        File.WriteAllText(_journalPath, "not json");

        var outcome = _creation.CompleteCreation();
        _compatibility.Error = "FM build 27.3.0 is not supported.";
        var onAnUnsupportedBuild = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.StartsWith("Safe continuation is unavailable. ", outcome.Error, StringComparison.Ordinal);
        Assert.Equal(outcome.Error, onAnUnsupportedBuild.Error);
        Assert.Equal("not json", File.ReadAllText(_journalPath));
        Assert.Equal(0, _fm.CurrentManagerReads);
    }

    [Fact]
    public void CompleteAndCancel_OnAnUnsupportedBuild_WithoutAPendingOperation_AreNotOurs()
    {
        // FM adds and aborts managers this feature has no part in, on every build.
        _compatibility.Error = "FM build 27.3.0 is not supported.";

        var completedWithoutJournal = _creation.CompleteCreation();
        var cancelledWithoutJournal = _creation.CancelCreation();
        SeedJournal(OperationState.IdentityVerified, originalUid: 1003, newManagerUid: 2000000001);
        var journalBefore = File.ReadAllText(_journalPath);
        var completedWithVerifiedJournal = _creation.CompleteCreation();
        var cancelledWithVerifiedJournal = _creation.CancelCreation();

        foreach (var outcome in new[]
        {
            completedWithoutJournal, cancelledWithoutJournal, completedWithVerifiedJournal, cancelledWithVerifiedJournal,
        })
        {
            Assert.Equal(IdentityCreationStatus.None, outcome.Status);
            Assert.Null(outcome.Error);
        }

        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
        Assert.Equal(0, _fm.CurrentManagerReads);
        Assert.Empty(_people.Reads);
    }

    // ---- CancelCreation ----

    [Theory]
    [InlineData(CurrentManagerStatus.NoManager)]
    [InlineData(CurrentManagerStatus.NoGame)]
    public void CancelCreation_NoManagerWasCreated_AbandonsThePendingOperationAndClearsTheJournal(CurrentManagerStatus status)
    {
        Assert.True(_creation.Apply(Select(Player)).Succeeded);
        _fm.CurrentManager = new CurrentManagerRead(status, null, null, null);

        var outcome = _creation.CancelCreation();

        Assert.Equal(IdentityCreationStatus.Cancelled, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Null(outcome.Error);
        Assert.Null(outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.Abandoned, outcome.Record!.State);
        Assert.Equal(1001, outcome.Record.OriginalUid);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
        Assert.Single(_fm.Applied);
        Assert.Equal(IdentityCreationStatus.None, _creation.CancelCreation().Status);
    }

    [Fact]
    public void CancelCreation_ManagerExistsAfterAll_VerifiesInsteadOfAbandoning()
    {
        ApplyAndLetFmCreateTheManager(Player);

        var outcome = _creation.CancelCreation();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
        Assert.Equal(ManagerUid, outcome.ManagerUid);
        Assert.Equal(OperationState.IdentityVerified, _journal.Read().Record!.State);
    }

    [Fact]
    public void CancelCreation_ManagerThatDoesNotCarryTheIdentity_AbandonsTheOperation_AlsoWhenThisRunAppliedIt()
    {
        // FM's abort says that the creation the selection was applied to is over. A manager FM
        // has all the same was not made from it, which is no failure of the selection.
        ApplyAndLetFmCreateTheManager(Player);
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "Jo Bloggs", "Bloggs"), ManagerRecordHint);

        var outcome = _creation.CancelCreation();

        Assert.Equal(IdentityCreationStatus.Abandoned, outcome.Status);
        Assert.Null(outcome.Error);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.Abandoned, outcome.Record!.State);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void CancelCreation_ThatCouldNotReadTheManager_StillEndsThisRunsClaimOnTheOperation()
    {
        Assert.True(_creation.Apply(Select(Player)).Succeeded);
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer 'GameCurrentManager'.");
        Assert.Equal(IdentityCreationStatus.Unreadable, _creation.CancelCreation().Status);

        // A manager the user then makes by hand, in another new career of the same run, is not
        // held against the selection they cancelled.
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "Jo Bloggs", "Bloggs"), ManagerRecordHint);
        var completed = _creation.CompleteCreation();

        Assert.Equal(IdentityCreationStatus.Abandoned, completed.Status);
        Assert.Null(completed.Error);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void CancelCreation_ThatCouldNotReadTheManager_LeavesAResumeToAbandonTheOperation_WhenThereIsNoManager()
    {
        Assert.True(_creation.Apply(Select(Player)).Succeeded);
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer 'GameCurrentManager'.");
        Assert.Equal(IdentityCreationStatus.Unreadable, _creation.CancelCreation().Status);

        // Before the abort the resume left the operation to its completion or cancel; that is over.
        _fm.CurrentManager = CurrentManagerRead.NoManager();
        var resumed = _creation.Resume();

        Assert.Equal(IdentityCreationStatus.Abandoned, resumed.Status);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void CancelCreation_WithoutAPendingOperation_LeavesAVerifiedOperationsOriginalCaptured()
    {
        // FM also aborts manager creations this feature has no part in, such as a second manager's.
        var played = new[] { new PlayingHistoryEntry("2025/26", "Synthetic Athletic", "Fictional Premier", 20, 5) };
        ApplyAndLetFmCreateTheManager(Player);
        Assert.True(_creation.CompleteCreation().Succeeded);

        Assert.Equal(IdentityCreationStatus.None, _creation.CancelCreation().Status);
        _people.Put(Player with { History = PersonHistory.Empty });
        var resumed = _creation.Resume();

        // The capture of this run still shows that the original has lost its history since.
        Assert.Equal(played, Player.History!.Playing);
        Assert.Equal(IdentityCreationStatus.Verified, resumed.Status);
        Assert.False(resumed.OriginalUnchanged);
    }

    [Fact]
    public void CancelCreation_PendingFromAnEarlierRun_AndAManagerThatIsNotTheSelections_AbandonsAndClearsTheJournal()
    {
        Assert.True(_creation.Apply(Select(Player)).Succeeded);
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "Jo Bloggs", "Bloggs"), ManagerRecordHint);

        var outcome = RestartedService().CancelCreation();

        Assert.Equal(IdentityCreationStatus.Abandoned, outcome.Status);
        Assert.Null(outcome.Error);
        Assert.Equal(OperationState.Abandoned, outcome.Record!.State);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void CancelCreation_ManagerUnreadable_DecidesNothingAndKeepsThePendingJournal()
    {
        Assert.True(_creation.Apply(Select(Player)).Succeeded);
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer 'GameCurrentManager'.");
        var journalBefore = File.ReadAllText(_journalPath);

        var outcome = _creation.CancelCreation();

        Assert.Equal(IdentityCreationStatus.Unreadable, outcome.Status);
        Assert.Equal(OperationState.IdentityPending, outcome.Record!.State);
        Assert.Equal("FM did not answer 'GameCurrentManager'.", outcome.Error);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
    }

    [Fact]
    public void CancelCreation_UnsupportedGameBuild_FailsBeforeAnyLiveReadAndKeepsThePendingJournal()
    {
        Assert.True(_creation.Apply(Select(Player)).Succeeded);
        var journalBefore = File.ReadAllText(_journalPath);
        var readsBefore = _fm.CurrentManagerReads;
        _compatibility.Error = "FM build 27.3.0 is not supported.";

        var outcome = _creation.CancelCreation();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.Equal("FM build 27.3.0 is not supported.", outcome.Error);
        Assert.Equal(readsBefore, _fm.CurrentManagerReads);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
    }

    [Fact]
    public void CancelCreation_WithoutAPendingOperation_DoesNothing()
    {
        var withoutJournal = _creation.CancelCreation();
        SeedJournal(OperationState.IdentityVerified, originalUid: 1003, newManagerUid: 2000000001);
        var journalBefore = File.ReadAllText(_journalPath);
        var withVerifiedJournal = _creation.CancelCreation();

        Assert.Equal(IdentityCreationStatus.None, withoutJournal.Status);
        Assert.Equal(IdentityCreationStatus.None, withVerifiedJournal.Status);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
        Assert.Equal(0, _fm.CurrentManagerReads);
    }

    // ---- Resume ----

    [Fact]
    public void Resume_WithoutJournal_ReportsNothing()
    {
        var outcome = _creation.Resume();

        Assert.Equal(IdentityCreationStatus.None, outcome.Status);
        Assert.Null(outcome.Record);
        Assert.Null(outcome.Error);
        Assert.Equal(0, _fm.CurrentManagerReads);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"version\":1,\"gameBuild\":\"27.1\",\"originalUid\":100,\"state\":\"IdentityPending\","
        + "\"createdAtUtc\":\"2026-12-30T12:00:00+00:00\",\"updatedAtUtc\":\"2026-12-30T12:00:00+00:00\"}")]
    public void Resume_UnreadableJournal_FailsClosedWithoutTouchingIt(string journalContents)
    {
        File.WriteAllText(_journalPath, journalContents);

        var outcome = _creation.Resume();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.StartsWith("Safe continuation is unavailable. ", outcome.Error, StringComparison.Ordinal);
        Assert.Null(outcome.Record);
        Assert.Equal(journalContents, File.ReadAllText(_journalPath));
        Assert.Equal(0, _fm.CurrentManagerReads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Resume_AfterAGameUpdate_RevalidatesCompatibilityBeforeContinuing(bool verifiedBeforeTheUpdate)
    {
        ApplyAndLetFmCreateTheManager(Player);
        if (verifiedBeforeTheUpdate)
        {
            Assert.True(_creation.CompleteCreation().Succeeded);
        }

        var journalBefore = File.ReadAllText(_journalPath);
        var readsBefore = _fm.CurrentManagerReads;
        _compatibility.Error = "FM build 27.3.0 is not supported.";

        var outcome = RestartedService().Resume();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.Equal("FM build 27.3.0 is not supported.", outcome.Error);
        Assert.Equal(1001, outcome.Record!.OriginalUid);
        Assert.Equal(readsBefore, _fm.CurrentManagerReads);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));

        _compatibility.Error = null;
        Assert.Equal(IdentityCreationStatus.Verified, RestartedService().Resume().Status);
    }

    [Fact]
    public void Resume_PendingAtStartUpWithoutAGame_DecidesNothingAndKeepsTheJournal()
    {
        Assert.True(_creation.Apply(Select(Player)).Succeeded);
        _fm.CurrentManager = CurrentManagerRead.NoGame();
        var journalBefore = File.ReadAllText(_journalPath);

        var outcome = RestartedService().Resume();

        Assert.Equal(IdentityCreationStatus.None, outcome.Status);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
    }

    [Fact]
    public void Resume_FmExitedBeforeTheManagerWasCreated_AbandonsAndClearsThePendingJournal()
    {
        Assert.True(_creation.Apply(Select(Player)).Succeeded);
        _fm.CurrentManager = CurrentManagerRead.NoManager();

        var outcome = RestartedService().Resume();

        Assert.Equal(IdentityCreationStatus.Abandoned, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.Null(outcome.Error);
        Assert.Null(outcome.ManagerUid);
        Assert.Equal(OperationState.Abandoned, outcome.Record!.State);
        Assert.Equal(1001, outcome.Record.OriginalUid);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
        Assert.Single(_fm.Applied);
    }

    [Fact]
    public void Resume_WhileTheCreationThisRunAppliedIsUnderWay_DecidesNothingAndKeepsTheJournal()
    {
        // FM may send a load or continue event between the apply and its add-manager event.
        var pending = _creation.Apply(Select(Player)).Operation;
        var journalBefore = File.ReadAllText(_journalPath);

        var outcome = _creation.Resume();

        Assert.Equal(IdentityCreationStatus.None, outcome.Status);
        Assert.Null(outcome.Error);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
        Assert.Equal(pending, _journal.Read().Record);

        // The completion still finds it and decides it.
        _fm.CreateManagerFromAppliedNames(ManagerUid, ManagerRecordHint);
        Assert.Equal(IdentityCreationStatus.Verified, _creation.CompleteCreation().Status);
    }

    [Fact]
    public void Resume_WhileTheCreationThisRunAppliedIsUnderWay_LeavesTheCancelToDecideIt()
    {
        Assert.True(_creation.Apply(Select(Player)).Succeeded);

        Assert.Equal(IdentityCreationStatus.None, _creation.Resume().Status);
        var cancelled = _creation.CancelCreation();

        Assert.Equal(IdentityCreationStatus.Cancelled, cancelled.Status);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void Resume_FmExitedAfterTheManagerWasCreatedButBeforeVerification_VerifiesFromLiveReadback()
    {
        ApplyAndLetFmCreateTheManager(Player);

        var outcome = RestartedService().Resume();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
        Assert.Equal(ManagerUid, outcome.ManagerUid);
        Assert.True(outcome.OriginalUnchanged);
        var journaled = _journal.Read().Record!;
        Assert.Equal(OperationState.IdentityVerified, journaled.State);
        Assert.Equal(ManagerUid, journaled.NewManagerUid);
        Assert.Equal(ManagerRecordHint, journaled.NewManagerRecordHint);
        Assert.Single(_fm.Applied);
    }

    [Fact]
    public void Resume_PendingButTheLoadedCareerHasAnotherManager_AbandonsAndClearsTheJournal()
    {
        Assert.True(_creation.Apply(Select(Player)).Succeeded);
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(2000000001, "Jo Bloggs", "Bloggs"), 3);

        var outcome = RestartedService().Resume();

        Assert.Equal(IdentityCreationStatus.Abandoned, outcome.Status);
        Assert.Null(outcome.Error);
        Assert.Equal(OperationState.Abandoned, outcome.Record!.State);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void Resume_PendingButTheLoadedCareerDoesNotHoldTheOriginal_AbandonsAndClearsTheJournal()
    {
        ApplyAndLetFmCreateTheManager(Player);
        _people.Remove(1001);

        var outcome = RestartedService().Resume();

        Assert.Equal(IdentityCreationStatus.Abandoned, outcome.Status);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }

    [Fact]
    public void Resume_PendingWithUnreadableOriginalOrManager_DecidesNothingAndKeepsTheJournal()
    {
        ApplyAndLetFmCreateTheManager(Player);
        var created = _fm.CurrentManager;
        var journalBefore = File.ReadAllText(_journalPath);

        _people.ReadFailure = "FM did not answer 'UniqueId'.";
        var unreadableOriginal = RestartedService().Resume();
        _people.ReadFailure = null;
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer 'GameCurrentManager'.");
        var unreadableManager = RestartedService().Resume();

        Assert.Equal(IdentityCreationStatus.Unreadable, unreadableOriginal.Status);
        Assert.Equal("FM did not answer 'UniqueId'.", unreadableOriginal.Error);
        Assert.Equal(IdentityCreationStatus.Unreadable, unreadableManager.Status);
        Assert.Equal("FM did not answer 'GameCurrentManager'.", unreadableManager.Error);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));

        _fm.CurrentManager = created;
        Assert.Equal(IdentityCreationStatus.Verified, RestartedService().Resume().Status);
    }

    [Fact]
    public void Resume_PendingAndTheManagerIsTheOriginalItself_FailsClosedAndMarksTheOperationFailed()
    {
        Assert.True(_creation.Apply(Select(Player)).Succeeded);
        _fm.CreateManagerFromAppliedNames(1001);

        var outcome = RestartedService().Resume();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.Equal("The created manager UID equals the original person UID." + Unconfirmed, outcome.Error);
        Assert.False(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.IdentityVerificationFailed, _journal.Read().Record!.State);
    }

    [Fact]
    public void Resume_VerifiedAfterSaveReloadAndContinue_StaysVerifiedWithoutWritingAnything()
    {
        ApplyAndLetFmCreateTheManager(Player);
        Assert.True(_creation.CompleteCreation().Succeeded);
        var journalBefore = File.ReadAllText(_journalPath);
        var verified = _journal.Read().Record;

        var sameSession = _creation.Resume();
        var afterRestart = RestartedService().Resume();
        var afterContinue = RestartedService().Resume();

        foreach (var outcome in new[] { sameSession, afterRestart, afterContinue })
        {
            Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
            Assert.True(outcome.Succeeded);
            Assert.Null(outcome.Error);
            Assert.Equal(ManagerUid, outcome.ManagerUid);
            Assert.True(outcome.OriginalUnchanged);
            Assert.Equal(verified, outcome.Record);
        }

        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
        Assert.Single(_fm.Applied);
    }

    [Theory]
    [InlineData(CurrentManagerStatus.NoGame)]
    [InlineData(CurrentManagerStatus.NoManager)]
    public void Resume_VerifiedWithoutAManagerToCompare_DecidesNothingAndKeepsTheJournal(CurrentManagerStatus status)
    {
        ApplyAndLetFmCreateTheManager(Player);
        Assert.True(_creation.CompleteCreation().Succeeded);
        var journalBefore = File.ReadAllText(_journalPath);
        _fm.CurrentManager = new CurrentManagerRead(status, null, null, null);

        var outcome = RestartedService().Resume();

        Assert.Equal(IdentityCreationStatus.None, outcome.Status);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
    }

    [Fact]
    public void Resume_VerifiedButAnotherCareerIsLoaded_DecidesNothingAndKeepsTheJournal()
    {
        // Loading an unrelated save is no failure, even when its manager has the same name.
        ApplyAndLetFmCreateTheManager(Player);
        Assert.True(_creation.CompleteCreation().Succeeded);
        var journalBefore = File.ReadAllText(_journalPath);
        _people.Reads.Clear();
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(2000000001, "Álex Sørensen", "Sørensen"), 3);

        var afterRestart = RestartedService().Resume();
        var sameSession = _creation.Resume();

        foreach (var outcome in new[] { afterRestart, sameSession })
        {
            Assert.Equal(IdentityCreationStatus.None, outcome.Status);
            Assert.Null(outcome.Error);
            Assert.Null(outcome.Record);
        }

        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
        Assert.Empty(_people.Reads);

        _fm.CreateManagerFromAppliedNames(ManagerUid, ManagerRecordHint);
        Assert.Equal(IdentityCreationStatus.Verified, RestartedService().Resume().Status);
    }

    [Fact]
    public void Resume_VerifiedButAManagerWithTheSameIdCarriesOtherNames_IsAnotherCareer_AndDecidesNothing()
    {
        // FM gives a career's human manager an id just above the database's highest, so the first
        // managers of two careers on one database can share it. FM does not rename a manager.
        ApplyAndLetFmCreateTheManager(Player);
        Assert.True(_creation.CompleteCreation().Succeeded);
        var journalBefore = File.ReadAllText(_journalPath);
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "Jo Bloggs", "Bloggs"), ManagerRecordHint);

        var afterRestart = RestartedService().Resume();
        var sameSession = _creation.Resume();

        foreach (var outcome in new[] { afterRestart, sameSession })
        {
            Assert.Equal(IdentityCreationStatus.None, outcome.Status);
            Assert.Null(outcome.Error);
        }

        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));

        // Back in its own career the operation is verified as before.
        _fm.CreateManagerFromAppliedNames(ManagerUid, ManagerRecordHint);
        Assert.Equal(IdentityCreationStatus.Verified, RestartedService().Resume().Status);
    }

    [Fact]
    public void Resume_VerifiedButTheCareerDoesNotHoldTheOriginal_IsAnotherCareer_AndDecidesNothing()
    {
        ApplyAndLetFmCreateTheManager(Player);
        Assert.True(_creation.CompleteCreation().Succeeded);
        var journalBefore = File.ReadAllText(_journalPath);
        _people.Remove(1001);

        var outcome = RestartedService().Resume();

        Assert.Equal(IdentityCreationStatus.None, outcome.Status);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
    }

    [Fact]
    public void Resume_VerifiedButAManagerWithTheSameIdAndNamesHasOtherPronouns_DecidesNothing()
    {
        ApplyAndLetFmCreateTheManager(Woman);
        Assert.True(_creation.CompleteCreation().Succeeded);
        var journalBefore = File.ReadAllText(_journalPath);
        _fm.CurrentManager = _fm.CurrentManager with { IsFemale = false };

        var outcome = RestartedService().Resume();

        Assert.Equal(IdentityCreationStatus.None, outcome.Status);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
    }

    [Fact]
    public void Resume_VerifiedWithUnreadableOriginalOrManager_DecidesNothingAndKeepsTheJournal()
    {
        ApplyAndLetFmCreateTheManager(Player);
        Assert.True(_creation.CompleteCreation().Succeeded);
        var created = _fm.CurrentManager;
        var journalBefore = File.ReadAllText(_journalPath);

        _people.ReadFailure = "FM did not answer 'UniqueId'.";
        var unreadableOriginal = RestartedService().Resume();
        _people.ReadFailure = null;
        _people.Remove(1001);
        var absentOriginal = RestartedService().Resume();
        _people.Put(Player);
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer 'GameCurrentManager'.");
        var unreadableManager = RestartedService().Resume();
        _fm.CurrentManager = new CurrentManagerRead(CurrentManagerStatus.Read, new PersonIdentity(0, string.Empty, string.Empty), null, null);
        var invalidManager = RestartedService().Resume();

        foreach (var outcome in new[] { unreadableOriginal, unreadableManager, invalidManager })
        {
            Assert.Equal(IdentityCreationStatus.Unreadable, outcome.Status);
            Assert.Equal(OperationState.IdentityVerified, outcome.Record!.State);
            Assert.False(outcome.OriginalUnchanged);
        }

        Assert.Equal(IdentityCreationStatus.None, absentOriginal.Status);

        Assert.Equal("FM did not answer 'UniqueId'.", unreadableOriginal.Error);
        Assert.Equal("FM did not answer 'GameCurrentManager'.", unreadableManager.Error);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));

        _fm.CurrentManager = created;
        Assert.Equal(IdentityCreationStatus.Verified, RestartedService().Resume().Status);
    }

    [Fact]
    public void Resume_VerifiedInTheSameSessionAfterTheOriginalPlayedOn_StaysVerified_AndTheOriginalCountsAsUnchanged()
    {
        ApplyAndLetFmCreateTheManager(Player);
        Assert.True(_creation.CompleteCreation().Succeeded);
        var journalBefore = File.ReadAllText(_journalPath);
        var playedOn = Player.History!.Playing.Append(new PlayingHistoryEntry("2027/28", "Fictional United", "Fictional League", 3, 1)).ToArray();
        _people.Put(Player with { History = Player.History with { Playing = playedOn } });

        var outcome = _creation.Resume();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
    }

    [Fact]
    public void Resume_VerifiedInTheSameSessionAfterTheOriginalLostACapturedRow_StaysVerifiedWithoutClaimingItUnchanged()
    {
        ApplyAndLetFmCreateTheManager(Player);
        Assert.True(_creation.CompleteCreation().Succeeded);
        var journalBefore = File.ReadAllText(_journalPath);
        _people.Put(Player with { History = PersonHistory.Empty });

        var outcome = _creation.Resume();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
        Assert.False(outcome.OriginalUnchanged);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
    }

    [Fact]
    public void Resume_RecordedIdentityFailure_IsReportedAgainInItsOwnCareer_WithoutChangingTheJournal()
    {
        ApplyAndLetFmCreateTheManager(Player);
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "Alex Sorensen", "Sorensen"), ManagerRecordHint);
        var failed = _creation.CompleteCreation();
        var journalBefore = File.ReadAllText(_journalPath);

        var sameSession = _creation.Resume();
        var afterRestart = RestartedService().Resume();

        Assert.Equal(IdentityCreationStatus.Failed, sameSession.Status);
        Assert.Equal(failed.Error, sameSession.Error);
        Assert.Equal(NameMismatch + Unchanged, sameSession.Error);
        Assert.True(sameSession.OriginalUnchanged);
        Assert.Equal(IdentityCreationStatus.Failed, afterRestart.Status);
        Assert.Equal(NameMismatch + Unconfirmed, afterRestart.Error);
        Assert.False(afterRestart.OriginalUnchanged);
        Assert.Equal(ManagerUid, afterRestart.ManagerUid);
        Assert.Equal(OperationState.IdentityVerificationFailed, afterRestart.Record!.State);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
    }

    [Fact]
    public void Resume_RecordedIdentityFailure_IsNotReportedWhereItsManagerIsNotTheCareers()
    {
        ApplyAndLetFmCreateTheManager(Player);
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "Alex Sorensen", "Sorensen"), ManagerRecordHint);
        Assert.Equal(IdentityCreationStatus.Failed, _creation.CompleteCreation().Status);
        var journalBefore = File.ReadAllText(_journalPath);
        _people.Reads.Clear();

        _fm.CurrentManager = CurrentManagerRead.NoGame();
        var withoutGame = RestartedService().Resume();
        _fm.CurrentManager = CurrentManagerRead.NoManager();
        var withoutManager = RestartedService().Resume();
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid + 1, "Alex Sorensen", "Sorensen"), 3);
        var anotherCareer = RestartedService().Resume();

        foreach (var outcome in new[] { withoutGame, withoutManager, anotherCareer })
        {
            Assert.Equal(IdentityCreationStatus.None, outcome.Status);
            Assert.Null(outcome.Error);
        }

        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
        Assert.Empty(_people.Reads);
    }

    [Fact]
    public void Resume_RecordedIdentityFailure_WhenTheManagerCannotBeRead_DecidesNothing()
    {
        ApplyAndLetFmCreateTheManager(Player);
        _fm.CurrentManager = CurrentManagerRead.Read(new PersonIdentity(ManagerUid, "Alex Sorensen", "Sorensen"), ManagerRecordHint);
        Assert.Equal(IdentityCreationStatus.Failed, _creation.CompleteCreation().Status);
        var journalBefore = File.ReadAllText(_journalPath);
        _fm.CurrentManager = CurrentManagerRead.Unreadable("FM did not answer 'GameCurrentManager'.");

        var outcome = RestartedService().Resume();

        Assert.Equal(IdentityCreationStatus.Unreadable, outcome.Status);
        Assert.Equal("FM did not answer 'GameCurrentManager'.", outcome.Error);
        Assert.Equal(OperationState.IdentityVerificationFailed, outcome.Record!.State);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
    }

    [Fact]
    public void Resume_RecordedFailureOfAManagerThatWasTheOriginalItself_IsReportedWhereThatPersonIsTheManager()
    {
        Assert.True(_creation.Apply(Select(Player)).Succeeded);
        _fm.CreateManagerFromAppliedNames(1001);
        Assert.Equal(IdentityCreationStatus.Failed, _creation.CompleteCreation().Status);
        Assert.Null(_journal.Read().Record!.NewManagerUid);

        var sameCareer = RestartedService().Resume();
        _fm.CreateManagerFromAppliedNames(ManagerUid);
        var anotherCareer = RestartedService().Resume();

        Assert.Equal(IdentityCreationStatus.Failed, sameCareer.Status);
        Assert.Equal("The created manager UID equals the original person UID." + Unconfirmed, sameCareer.Error);
        Assert.Equal(IdentityCreationStatus.None, anotherCareer.Status);
    }

    [Theory]
    [InlineData(OperationState.HistoryPending)]
    [InlineData(OperationState.HistoryVerified)]
    [InlineData(OperationState.RetirementPending)]
    public void Resume_JournalOfALaterStep_IsLeftToThatStep(OperationState state)
    {
        SeedJournal(state, originalUid: 1001, newManagerUid: ManagerUid);
        var journalBefore = File.ReadAllText(_journalPath);

        var outcome = _creation.Resume();

        Assert.Equal(IdentityCreationStatus.Failed, outcome.Status);
        Assert.Contains(state.ToString(), outcome.Error, StringComparison.Ordinal);
        Assert.Equal(state, outcome.Record!.State);
        Assert.Equal(journalBefore, File.ReadAllText(_journalPath));
        Assert.Equal(0, _fm.CurrentManagerReads);
    }

    [Fact]
    public void NoOperation_EverReturnsAwaitingManagerExceptCompleteCreation()
    {
        var statuses = new List<IdentityCreationStatus>();
        foreach (var current in new[] { CurrentManagerRead.NoManager(), CurrentManagerRead.NoGame() })
        {
            foreach (var verifyFirst in new[] { false, true })
            {
                _journal.Clear();
                _fm.CurrentManager = CurrentManagerRead.NoManager();
                Assert.True(_creation.Apply(Select(Player)).Succeeded);
                if (verifyFirst)
                {
                    _fm.CreateManagerFromAppliedNames(ManagerUid);
                    Assert.True(_creation.CompleteCreation().Succeeded);
                }

                _fm.CurrentManager = current;
                statuses.Add(RestartedService().Resume().Status);
                statuses.Add(_creation.CancelCreation().Status);
            }
        }

        Assert.DoesNotContain(IdentityCreationStatus.AwaitingManager, statuses);
    }

    private static ExistingPersonSelectionResult Select(PersonRecord person) =>
        ExistingPersonSelectionResult.ConfirmedSelection(person);

    /// <summary>A service as a new FM process builds it: with the journal on disk and nothing remembered.</summary>
    private ExistingPersonIdentityCreation RestartedService() => NewService();

    private ExistingPersonIdentityCreation NewService() =>
        new(_people, _fm, _journal, new OperationStateMachine(() => _now), _compatibility);

    private OperationRecord ApplyAndLetFmCreateTheManager(PersonRecord person)
    {
        var applied = _creation.Apply(Select(person));
        Assert.Equal(SelectionApplyStatus.Applied, applied.Status);
        _fm.CreateManagerFromAppliedNames(ManagerUid, ManagerRecordHint);
        return applied.Operation!;
    }

    private void SeedJournal(OperationState state, int originalUid, int? newManagerUid = null, string? outcome = null)
    {
        var record = new OperationRecord(
            OperationJournal.CurrentVersion,
            GameBuild,
            originalUid,
            newManagerUid,
            state,
            _now.AddDays(-1),
            _now.AddDays(-1),
            outcome);
        Assert.True(_journal.Write(record).Succeeded);
    }

    /// <summary>Makes every journal write fail by putting a directory where the journal's temporary file goes.</summary>
    private void BlockJournalWrites() => Directory.CreateDirectory(_journalPath + ".tmp");

    private void UnblockJournalWrites() => Directory.Delete(_journalPath + ".tmp");

    private void AssertNothingStarted()
    {
        Assert.Empty(_fm.Applied);
        Assert.Empty(_people.Reads);
        Assert.Equal(JournalReadStatus.Missing, _journal.Read().Status);
    }
}
