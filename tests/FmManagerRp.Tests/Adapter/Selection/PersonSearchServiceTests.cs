using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class PersonSearchServiceTests
{
    private readonly FakeCareer _career = new();
    private readonly PersonDirectory _directory = new();
    private readonly ManualClock _clock = new();
    private readonly List<(TimeSpan At, Action Run)> _scheduled = new();

    private FakeGameInterop Interop => _career.Interop;

    [Fact]
    public void Search_WithoutAGame_FailsWithTheGamesError_AndOpensNothing()
    {
        Interop.Game = GameRead.NoGame();

        var read = NewService().Search("ada");

        Assert.False(read.Succeeded);
        Assert.Equal("No game is open in FM.", read.Error);
        Assert.Empty(Interop.Watches);
        Assert.Empty(Interop.Reads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Search_WhenTheGameHasNoSearch_Fails(bool unanswered)
    {
        _career.Set(
            FakeCareer.Game,
            "Search",
            unanswered ? ChannelAnswer.Unanswered("Search") : ChannelAnswer.Null);

        var read = NewService().Search("ada");

        Assert.False(read.Succeeded);
        Assert.StartsWith("FM's search is unavailable", read.Error, StringComparison.Ordinal);
        Assert.Empty(Interop.Watches);
    }

    [Fact]
    public void Search_WhenNoCareerIsLoaded_SaysSo_AndAsksFmsSearchNothing()
    {
        // As FM answers at the main menu and in Manager Profiles: a search that belongs to no session.
        _career.Set(
            FakeCareer.Game,
            "Search",
            InteropValue.FromReference(FmReference.Create(
                "FM.UI.SearchReference",
                (FourCharacterCode.Of("110 "), 98),
                (FourCharacterCode.Of("Guid"), 0),
                (FourCharacterCode.Of("fzsr"), 1),
                (FourCharacterCode.Of("type"), 0))));

        var read = NewService().Search("eriksen");

        Assert.False(read.Succeeded);
        Assert.Equal(
            "No career is loaded, so FM has nobody to search. Existing people can be selected while the manager "
            + "of a new career is created, after its database has loaded; not in Manager Profiles.",
            read.Error);

        // No channel is opened on that search, so nothing can be written to it either.
        Assert.Empty(Interop.Watches);
    }

    [Fact]
    public void FirstSearch_WaitsForWhatFmStillHeld_BeforeItWritesItsText()
    {
        // FM answers a freshly opened channel with the list of whatever was searched before. It
        // arrives a few ticks after the open, so a text written at once would take it for its answer.
        var stale = _career.AddSearchResult(0, _career.AddPerson(0, 4000, "Earlier Search", "Search"));
        var wanted = _career.AddSearchResult(1, _career.AddPerson(1, 4001, "Ada Lovelace", "Lovelace"));
        Interop.OnWatch = watch => After(TimeSpan.FromMilliseconds(40), () =>
        {
            watch.Deliver("PersonList", new InteropListValue(new[] { InteropValue.FromReference(stale) }));
            watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(true));
        });
        _career.SearchAnswers("ada", watch => After(TimeSpan.FromMilliseconds(300), () =>
        {
            watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(false));
            watch.Deliver("PersonList", new InteropListValue(new[] { InteropValue.FromReference(wanted) }));
            watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(true));
        }));

        var read = NewService().Search("ada");

        Assert.True(read.Succeeded);
        Assert.Equal(new[] { 4001 }, read.Candidates.Select(candidate => candidate.Uid));
    }

    [Fact]
    public void FirstSearch_OpensOneWatchOnFmsSearch_AndLaterSearchesWriteThroughIt()
    {
        _career.SearchFinds("ada");
        _career.SearchFinds("adam");
        var service = NewService();

        service.Search("ada");
        service.Search("adam");

        var watch = Assert.Single(Interop.Watches);
        Assert.Equal(FakeCareer.Search, watch.Target);
        Assert.Equal(new[] { "Name", "PersonList", "SearchIsFinished" }, watch.Requests.Select(request => request.Property));
        Assert.All(watch.Requests, request => Assert.Equal(FakeCareer.Search, request.Target));
        Assert.Equal(
            new[] { ("Name", InteropValue.FromString("ada")), ("Name", InteropValue.FromString("adam")) },
            watch.Writes);
        Assert.False(watch.IsDisposed);

        // FM's search is asked for once, when the watch is opened.
        Assert.Single(Interop.Reads, batch => batch.Any(request => request.Property == "Search"));
    }

    [Fact]
    public void Search_ReturnsThePeopleFmFound_InFmsOrder_WithWhatDistinguishesThem()
    {
        var england = _career.Nation(1, "England");
        var hungary = _career.Nation(2, "Magyarország");
        var rovers = _career.Club(10, "Ashby Rovers");
        var ada = _career.AddPerson(index: 40, uid: 9001, "Ada Okafor", "Okafor", rovers);
        var bela = _career.AddPerson(index: 41, uid: 9002, "Béla Kovács", "Kovács");
        _career.Set(bela, "IsRetired", InteropValue.FromBoolean(true));
        _career.SearchFinds(
            "a",
            _career.AddSearchResult(1, bela, "Béla Kovács", job: null, hungary),
            _career.AddSearchResult(2, ada, "Ada Okafor", "Player", england));

        var read = NewService().Search("a");

        Assert.True(read.Succeeded);
        Assert.False(read.Truncated);
        Assert.Equal(
            new[]
            {
                PersonCandidate.Readable(new PersonSummary(
                    new PersonIdentity(9002, "Béla Kovács", "Kovács"),
                    new PersonTraits(false, false, false, true),
                    new PersonDetails(Nationality: "Magyarország"),
                    41)),
                PersonCandidate.Readable(new PersonSummary(
                    new PersonIdentity(9001, "Ada Okafor", "Okafor"),
                    PersonTraits.Real,
                    new PersonDetails(Nationality: "England", Job: "Player", Club: "Ashby Rovers"),
                    40)),
            },
            read.Candidates);
    }

    [Fact]
    public void Search_ReadsTheDetailsInThreeBatches_HoweverManyPeopleThereAre()
    {
        var nation = _career.Nation(1, "England");
        var club = _career.Club(10, "Ashby Rovers");
        var results = Enumerable.Range(0, 12)
            .Select(index => _career.AddSearchResult(
                index,
                _career.AddPerson(index, 9000 + index, "Person " + index, "Person", club),
                "Person " + index,
                "Player",
                nation))
            .ToArray();
        _career.SearchFinds("per", results);

        var read = NewService().Search("per");

        Assert.Equal(12, read.Candidates.Count);
        var batches = Interop.Reads.Where(batch => batch.All(request => request.Property != "Search")).ToArray();
        Assert.Equal(3, batches.Length);

        Assert.All(batches[0], request => Assert.Equal("FM.UI.SearchResultReference", request.Target.TypeName));
        Assert.Equal(
            new[] { "JobString", "LinkedRecord", "Name", "Nation", "RowData" },
            batches[0].Select(request => request.Property).Distinct().OrderBy(name => name, StringComparer.Ordinal));
        Assert.Equal(12 * 5, batches[0].Count);

        Assert.All(batches[1], request => Assert.Equal("FM.UI.PersonReference", request.Target.TypeName));
        Assert.Equal(
            new[] { "Club", "IsHuman", "IsRetired", "IsVirtual", "Name", "Regenerated", "Surname", "UniqueId" },
            batches[1].Select(request => request.Property).Distinct().OrderBy(name => name, StringComparer.Ordinal));
        Assert.Equal(12 * 8, batches[1].Count);

        // One nation and one club, each named once.
        Assert.Equal(
            new[] { (nation, "Name"), (club, "Name") },
            batches[2].Select(request => (request.Target, request.Property)));
    }

    [Fact]
    public void Search_NeverReadsFromAWatchCallback()
    {
        _career.SearchFinds("ada", _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor")));

        NewService().Search("ada");

        Assert.Empty(Interop.CallsFromWatchCallbacks);
    }

    [Fact]
    public void BlankSearch_IsAskedOfFm_AndItsEmptyAnswerIsAResultNotAFailure()
    {
        _career.SearchAnswers(string.Empty, InteropValue.Null);
        var service = NewService();

        var read = service.Search(string.Empty);

        Assert.True(read.Succeeded);
        Assert.Empty(read.Candidates);
        Assert.False(read.Truncated);
        Assert.Null(read.Error);
        Assert.Equal(new[] { ("Name", InteropValue.FromString(string.Empty)) }, Interop.Watches.Single().Writes);
    }

    [Fact]
    public void Search_ThatFindsNobody_IsAnEmptyResult()
    {
        _career.SearchFinds("zzzz");

        var read = NewService().Search("zzzz");

        Assert.True(read.Succeeded);
        Assert.Empty(read.Candidates);
        Assert.Null(read.Error);
    }

    [Fact]
    public void Search_WhoseListCannotBeRead_Fails_AndIsNotAnEmptyResult()
    {
        _career.SearchAnswers("ada", new InteropInvalidValue("FM's value could not be read: boom"));
        _career.SearchAnswers("bob", InteropValue.FromString("not a list"));
        var service = NewService();

        var invalid = service.Search("ada");
        var notAList = service.Search("bob");

        Assert.False(invalid.Succeeded);
        Assert.Contains("boom", invalid.Error, StringComparison.Ordinal);
        Assert.False(notAList.Succeeded);
        Assert.Contains("not a list", notAList.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Search_TakesAtMostFortyPeople_AndSaysWhenFmHadMore()
    {
        var results = Enumerable.Range(0, 41)
            .Select(index => _career.AddSearchResult(index, _career.AddPerson(index, 9000 + index, "Person " + index, "Person")))
            .ToArray();
        _career.SearchFinds("forty", results.Take(40).ToArray());
        _career.SearchFinds("more", results);
        var service = NewService();

        var exactly = service.Search("forty");
        var more = service.Search("more");

        Assert.Equal(40, PersonSearchService.MaxResults);
        Assert.Equal(40, exactly.Candidates.Count);
        Assert.False(exactly.Truncated);
        Assert.Equal(40, more.Candidates.Count);
        Assert.True(more.Truncated);
        Assert.Equal(Enumerable.Range(9000, 40), more.Candidates.Select(candidate => candidate.Uid));

        // The person beyond the page is not read at all.
        Assert.DoesNotContain(
            Interop.Reads.SelectMany(batch => batch),
            request => request.Target.Equals(results[40]) || request.Target.Equals(FakeCareer.PersonAt(40)));
    }

    [Fact]
    public void Search_WhenFmFoundMoreThanWasCopied_SaysThatFmHadMore_HoweverFewWereCopied()
    {
        var results = Enumerable.Range(0, 12)
            .Select(index => _career.AddSearchResult(index, _career.AddPerson(index, 9000 + index, "Person " + index, "Person")))
            .Select(InteropValue.FromReference)
            .ToArray();
        _career.SearchAnswers("an", new InteropListValue(results, totalCount: 30_000));
        var service = NewService();

        var read = service.Search("an");

        Assert.True(read.Succeeded);
        Assert.Equal(12, read.Candidates.Count);
        Assert.True(read.Truncated);
    }

    [Fact]
    public void ListItemThatIsNoSearchResult_IsAnUnreadableCandidateInItsPlace()
    {
        var ada = _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor"));
        var bob = _career.AddSearchResult(2, _career.AddPerson(41, 9002, "Bob Okafor", "Okafor"));
        _career.SearchAnswers("oka", new InteropListValue(new[]
        {
            InteropValue.FromReference(ada),
            InteropValue.FromString("stray"),
            InteropValue.FromReference(bob),
        }));

        var read = NewService().Search("oka");

        Assert.Equal(new[] { 9001, 0, 9002 }, read.Candidates.Select(candidate => candidate.Uid));
        Assert.Null(read.Candidates[1].Person);
        Assert.False(string.IsNullOrWhiteSpace(read.Candidates[1].ReadError));
    }

    [Fact]
    public void RowDataThatIsNoPerson_FallsBackToTheLinkedRecord()
    {
        var person = _career.AddPerson(40, 9001, "Ada Okafor", "Okafor");
        var result = _career.AddSearchResult(1, person: null, "Ada Okafor");
        _career.Set(result, "RowData", InteropValue.FromReference(_career.Club(10, "Ashby Rovers")));
        _career.Set(result, "LinkedRecord", InteropValue.FromReference(person));
        _career.SearchFinds("ada", result);

        var read = NewService().Search("ada");

        var candidate = Assert.Single(read.Candidates);
        Assert.Equal(9001, candidate.Uid);
        Assert.Equal(40, candidate.Person!.RecordHint);
    }

    [Fact]
    public void LinkedRecordOfAnotherClass_ThatAddressesAPersonRecord_IsReadAsThatPerson()
    {
        // FM's own table says a search result links to another search result, not to a person
        // reference. What matters is the record it addresses.
        _career.AddPerson(40, 9001, "Ada Okafor", "Okafor");
        var result = _career.AddSearchResult(1, person: null, "Ada Okafor");
        _career.Set(result, "LinkedRecord", InteropValue.FromReference(FakeCareer.Record("FM.UI.SearchResultReference", table: 1, index: 40)));
        _career.SearchFinds("ada", result);

        var read = NewService().Search("ada");

        var candidate = Assert.Single(read.Candidates);
        Assert.Null(candidate.ReadError);
        Assert.Equal(9001, candidate.Uid);
        Assert.Equal(40, candidate.Person!.RecordHint);
        Assert.True(_directory.TryGet(9001, out var remembered));
        Assert.Equal(FakeCareer.PersonAt(40), remembered);
    }

    [Fact]
    public void ResultThatAddressesAPersonRecordItself_IsReadAsThatPerson()
    {
        _career.AddPerson(40, 9001, "Ada Okafor", "Okafor");
        var result = FakeCareer.Record("FM.UI.SearchResultReference", table: 1, index: 40);
        _career.Set(result, "RowData", InteropValue.Null);
        _career.Set(result, "LinkedRecord", InteropValue.Null);
        _career.Set(result, "Name", InteropValue.FromString("Ada Okafor"));
        _career.Set(result, "JobString", InteropValue.FromString("Player"));
        _career.Set(result, "Nation", InteropValue.Null);
        _career.SearchFinds("ada", result);

        var read = NewService().Search("ada");

        var candidate = Assert.Single(read.Candidates);
        Assert.Equal(9001, candidate.Uid);
        Assert.Equal(40, candidate.Person!.RecordHint);
        Assert.Equal("Player", candidate.Person.Details!.Job);
    }

    [Fact]
    public void RowDataThatIsAPersonReference_IsUsedAsFmHandedItOut()
    {
        // FM's own reference keeps its pairs, whatever order or extras it has.
        var kind = FourCharacterCode.Of("110 ");
        var handedOut = FmReference.Create(
            "FM.UI.PersonReference",
            (FourCharacterCode.Of("dref"), (1 << 24) | 40),
            (FourCharacterCode.Of("Guid"), 7001),
            (kind, 28));
        _career.Set(handedOut, "UniqueId", InteropValue.FromInteger(9001));
        _career.Set(handedOut, "Name", InteropValue.FromString("Ada Okafor"));
        _career.Set(handedOut, "Surname", InteropValue.FromString("Okafor"));
        foreach (var flag in new[] { "IsVirtual", "Regenerated", "IsRetired" })
        {
            _career.Set(handedOut, flag, InteropValue.FromBoolean(false));
        }

        _career.Set(handedOut, "IsHuman", InteropValue.Null);
        _career.Set(handedOut, "Club", InteropValue.Null);
        _career.SearchFinds("ada", _career.AddSearchResult(1, handedOut));

        var read = NewService().Search("ada");

        Assert.Equal(9001, Assert.Single(read.Candidates).Uid);
        Assert.True(_directory.TryGet(9001, out var remembered));
        Assert.Equal(handedOut, remembered);
    }

    [Fact]
    public void ResultWithoutAnyPerson_IsUnreadable_AndSaysWhichResult()
    {
        var result = _career.AddSearchResult(1, person: null, "Ashby Rovers");
        _career.Set(result, "RowData", InteropValue.FromReference(_career.Club(10, "Ashby Rovers")));
        _career.SearchFinds("ash", result);

        var read = NewService().Search("ash");

        var candidate = Assert.Single(read.Candidates);
        Assert.Equal(0, candidate.Uid);
        Assert.Null(candidate.Person);
        Assert.Contains("Ashby Rovers", candidate.ReadError, StringComparison.Ordinal);
        Assert.Contains("RowData", candidate.ReadError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("zero")]
    [InlineData("negative")]
    [InlineData("text")]
    [InlineData("unanswered")]
    [InlineData("too large")]
    public void PersonWithoutAPositiveUniqueId_IsUnreadableWithUidZero(string shape)
    {
        var person = _career.AddPerson(40, 9001, "Ada Okafor", "Okafor");
        _career.Set(person, "UniqueId", shape switch
        {
            "null" => ChannelAnswer.Null,
            "zero" => ChannelAnswer.Of(InteropValue.FromInteger(0)),
            "negative" => ChannelAnswer.Of(InteropValue.FromInteger(-5)),
            "text" => ChannelAnswer.Of(InteropValue.FromString("9001")),
            "too large" => ChannelAnswer.Of(InteropValue.FromInteger(1L + int.MaxValue)),
            _ => ChannelAnswer.Unanswered("UniqueId"),
        });
        _career.SearchFinds("ada", _career.AddSearchResult(1, person));

        var candidate = Assert.Single(NewService().Search("ada").Candidates);

        Assert.Equal(0, candidate.Uid);
        Assert.Null(candidate.Person);
        Assert.Contains("'UniqueId'", candidate.ReadError, StringComparison.Ordinal);
        Assert.False(_directory.TryGet(9001, out _));
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("Surname")]
    public void PersonWhoseNameIsNotText_IsUnreadable_AndTheReasonNamesTheMember(string member)
    {
        var person = _career.AddPerson(40, 9001, "Ada Okafor", "Okafor");
        _career.Set(person, member, InteropValue.Null);
        _career.SearchFinds("ada", _career.AddSearchResult(1, person));

        var candidate = Assert.Single(NewService().Search("ada").Candidates);

        Assert.Equal(9001, candidate.Uid);
        Assert.Null(candidate.Person);
        Assert.Contains($"'{member}'", candidate.ReadError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("IsVirtual", "null")]
    [InlineData("IsVirtual", "unanswered")]
    [InlineData("Regenerated", "null")]
    [InlineData("Regenerated", "number")]
    [InlineData("IsRetired", "null")]
    [InlineData("IsRetired", "invalid")]
    [InlineData("IsHuman", "number")]
    [InlineData("IsHuman", "unanswered")]
    [InlineData("IsHuman", "invalid")]
    public void PersonWhoseFlagIsNotABoolean_IsUnreadable_AndTheReasonNamesTheMember(string member, string shape)
    {
        var person = _career.AddPerson(40, 9001, "Ada Okafor", "Okafor");
        _career.Set(person, member, shape switch
        {
            "null" => ChannelAnswer.Null,
            "number" => ChannelAnswer.Of(InteropValue.FromInteger(1)),
            "invalid" => ChannelAnswer.Of(new InteropInvalidValue("FM's boolean value could not be read.")),
            _ => ChannelAnswer.Unanswered(member),
        });
        _career.SearchFinds("ada", _career.AddSearchResult(1, person));

        var candidate = Assert.Single(NewService().Search("ada").Candidates);

        Assert.Equal(9001, candidate.Uid);
        Assert.Null(candidate.Person);
        Assert.Contains($"'{member}'", candidate.ReadError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void IsHuman_MayBeEmpty_WhichMeansNotHumanManaged(bool? answer, bool expected)
    {
        var person = _career.AddPerson(40, 9001, "Ada Okafor", "Okafor");
        _career.Set(person, "IsHuman", answer is { } value ? InteropValue.FromBoolean(value) : InteropValue.Null);
        _career.SearchFinds("ada", _career.AddSearchResult(1, person));

        var candidate = Assert.Single(NewService().Search("ada").Candidates);

        Assert.Equal(expected, candidate.Person!.Traits!.IsHumanManaged);
    }

    [Fact]
    public void GeneratedAndNewgenFlags_ReachTheCoreAsTraits()
    {
        var generated = _career.AddPerson(40, 9001, "Gen Erated", "Erated");
        _career.Set(generated, "IsVirtual", InteropValue.FromBoolean(true));
        var newgen = _career.AddPerson(41, 9002, "New Gen", "Gen");
        _career.Set(newgen, "Regenerated", InteropValue.FromBoolean(true));
        _career.SearchFinds("gen", _career.AddSearchResult(1, generated), _career.AddSearchResult(2, newgen));

        var read = NewService().Search("gen");

        Assert.Equal(new PersonTraits(true, false, false, false), read.Candidates[0].Person!.Traits);
        Assert.Equal(new PersonTraits(false, true, false, false), read.Candidates[1].Person!.Traits);
    }

    [Fact]
    public void MissingOptionalDetails_AreNull_AndNeverAnError()
    {
        var unnamedClub = FakeCareer.Record("FM.UI.ClubReference", 3, 77);
        var unnamedNation = FakeCareer.Record("FM.UI.NationReference", 10, 78);
        _career.Set(unnamedNation, "Name", InteropValue.Null);
        var person = _career.AddPerson(40, 9001, "Ada Okafor", "Okafor", unnamedClub);
        var result = _career.AddSearchResult(1, person, name: null, job: null, unnamedNation);
        _career.Set(result, "JobString", ChannelAnswer.Unanswered("JobString"));
        var bare = _career.AddPerson(41, 9002, "Bob Okafor", "Okafor");
        _career.Set(bare, "Club", ChannelAnswer.Failed("FM did not answer in time."));
        _career.SearchFinds("oka", result, _career.AddSearchResult(2, bare));

        var read = NewService().Search("oka");

        Assert.All(read.Candidates, candidate =>
        {
            Assert.Null(candidate.ReadError);
            Assert.Equal(new PersonDetails(), candidate.Person!.Details);
        });
    }

    [Fact]
    public void UnicodeText_IsPreservedExactly()
    {
        // Composed and decomposed forms, a non-Latin script and a character outside the basic plane.
        const string Name = "Ádám Sźymański-Þórsson";
        const string Decomposed = "A\u0301da\u0301m";
        const string Club = "Fußballclub Ørsted 李小龍 𝔉";
        const string Nation = "Côte d’Ivoire";
        const string Job = "Entraîneur adjoint · Тренер";
        var person = _career.AddPerson(40, 9001, Name, Decomposed, _career.Club(10, Club));
        _career.SearchFinds("ádám", _career.AddSearchResult(1, person, Name, Job, _career.Nation(1, Nation)));

        var summary = Assert.Single(NewService().Search("ádám").Candidates).Person!;

        Assert.Equal(Name, summary.Identity.Name);
        Assert.Equal(Decomposed, summary.Identity.Surname);
        Assert.NotEqual("Ádám", summary.Identity.Surname);
        Assert.Equal(Club, summary.Details!.Club);
        Assert.Equal(Nation, summary.Details.Nationality);
        Assert.Equal(Job, summary.Details.Job);
        Assert.Equal(("Name", InteropValue.FromString("ádám")), Interop.Watches.Single().Writes.Single());
    }

    [Fact]
    public void PeopleWithTheSameName_StayDistinctByUniqueIdAndRecord()
    {
        var first = _career.AddPerson(40, 9001, "John Smith", "Smith", _career.Club(10, "Ashby Rovers"));
        var second = _career.AddPerson(41, 9002, "John Smith", "Smith", _career.Club(11, "Bexley Town"));
        _career.SearchFinds("john smith", _career.AddSearchResult(1, first, "John Smith"), _career.AddSearchResult(2, second, "John Smith"));

        var read = NewService().Search("john smith");

        Assert.Equal(new[] { 9001, 9002 }, read.Candidates.Select(candidate => candidate.Uid));
        Assert.Equal(new int?[] { 40, 41 }, read.Candidates.Select(candidate => candidate.Person!.RecordHint));
        Assert.Equal(new[] { "Ashby Rovers", "Bexley Town" }, read.Candidates.Select(candidate => candidate.Person!.Details!.Club));
    }

    [Fact]
    public void ReadablePeople_AreRememberedInTheDirectory_AndUnreadableOnesAreNot()
    {
        var ada = _career.AddPerson(40, 9001, "Ada Okafor", "Okafor");
        var broken = _career.AddPerson(41, 9002, "Bob Okafor", "Okafor");
        _career.Set(broken, "Surname", InteropValue.Null);
        _career.SearchFinds("oka", _career.AddSearchResult(1, ada), _career.AddSearchResult(2, broken));

        NewService().Search("oka");

        Assert.True(_directory.TryGet(9001, out var remembered));
        Assert.Equal(ada, remembered);
        Assert.False(_directory.TryGet(9002, out _));
    }

    [Fact]
    public void SearchForNewText_ReturnsFmsNewList_NotThePreviousTextsList()
    {
        _career.SearchFinds("ada", _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor")));
        _career.SearchFinds("bob", _career.AddSearchResult(2, _career.AddPerson(41, 9002, "Bob Marsh", "Marsh")));
        var service = NewService();

        var first = service.Search("ada");
        var second = service.Search("bob");

        Assert.Equal(new[] { 9001 }, first.Candidates.Select(candidate => candidate.Uid));
        Assert.Equal(new[] { 9002 }, second.Candidates.Select(candidate => candidate.Uid));
    }

    [Fact]
    public void SearchForNewText_WaitsForFm_EvenWhenThePreviousSearchLeftAFinishedList()
    {
        var bob = _career.AddSearchResult(2, _career.AddPerson(41, 9002, "Bob Marsh", "Marsh"));
        _career.SearchFinds("ada", _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor")));

        // FM takes a second to react to the new text; until then only the old list and flag stand.
        _career.SearchAnswers("bob", watch => After(TimeSpan.FromSeconds(1), () =>
        {
            watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(false));
            watch.Deliver("PersonList", new InteropListValue(new[] { InteropValue.FromReference(bob) }));
            watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(true));
        }));
        var service = NewService();
        service.Search("ada");
        var started = _clock.Read();

        var second = service.Search("bob");

        Assert.Equal(new[] { 9002 }, second.Candidates.Select(candidate => candidate.Uid));
        Assert.True(_clock.Read() - started >= TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void SameTextAgain_IsAnsweredFromFmsLastAnswer_WithoutWritingOrWaiting()
    {
        // FM sends nothing for a text that does not change, so asking it again would only wait.
        _career.SearchFinds("ada", _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor")));
        var service = NewService();
        service.Search("ada");
        var started = _clock.Read();
        var writesBefore = Interop.Watches.Single().Writes.Count;

        var again = service.Search("ada");

        Assert.True(again.Succeeded);
        Assert.Equal(new[] { 9001 }, again.Candidates.Select(candidate => candidate.Uid));
        Assert.Equal(started, _clock.Read());
        Assert.Equal(writesBefore, Interop.Watches.Single().Writes.Count);
    }

    [Fact]
    public void TextAfterAnother_IsWrittenAgain_EvenWhenItWasAnsweredEarlier()
    {
        _career.SearchFinds("ada", _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor")));
        _career.SearchFinds("bob", _career.AddSearchResult(2, _career.AddPerson(41, 9002, "Bob Marsh", "Marsh")));
        var service = NewService();
        service.Search("ada");
        service.Search("bob");

        var again = service.Search("ada");

        Assert.Equal(new[] { 9001 }, again.Candidates.Select(candidate => candidate.Uid));
        Assert.Equal(
            new[] { "ada", "bob", "ada" },
            Interop.Watches.Single().Writes.Select(write => ((InteropStringValue)write.Value).Value));
    }

    [Fact]
    public void TextAnsweredBeforeAnotherThatFailed_IsWrittenAgain_BecauseFmNoLongerHoldsIt()
    {
        _career.SearchFinds("ada", _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor")));
        _career.SearchAnswers("bob", watch => watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(false)));
        var service = NewService();
        service.Search("ada");
        Assert.Equal("FM's search did not finish.", service.Search("bob").Error);

        var again = service.Search("ada");

        Assert.Equal(new[] { 9001 }, again.Candidates.Select(candidate => candidate.Uid));
        Assert.Equal(
            new[] { "ada", "bob", "ada" },
            Interop.Watches.Single().Writes.Select(write => ((InteropStringValue)write.Value).Value));

        // Another text is a change in itself; FM's search is not reset for it.
        Assert.Empty(Interop.Events);
    }

    [Fact]
    public void NewTextThatFmStaysSilentOn_AfterAnAnsweredOne_KeepsTheListFmHolds()
    {
        // The new text changed nothing in FM's search, so FM sent nothing.
        _career.SearchFinds("ada", _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor")));
        var service = NewService();
        service.Search("ada");
        var started = _clock.Read();

        var next = service.Search("ada ");

        Assert.True(next.Succeeded);
        Assert.Equal(new[] { 9001 }, next.Candidates.Select(candidate => candidate.Uid));
        Assert.True(_clock.Read() - started >= SearchExchange.SilencePatience);
        Assert.True(_clock.Read() - started < SearchExchange.Longest);
    }

    [Fact]
    public void FirstSearch_ThatFmNeverAnswers_Fails_AndIsNotAnEmptyResult()
    {
        var service = NewService();

        var read = service.Search("ada");

        Assert.False(read.Succeeded);
        Assert.Equal("FM's search did not answer. It may not be available at this stage of career creation.", read.Error);
        Assert.True(_clock.Read() < SearchExchange.Longest);
        Assert.Empty(read.Candidates);
    }

    [Fact]
    public void FirstSearch_WhenFmAnswersOnlyTheOpening_Fails_AndDoesNotShowWhatFmStillHeld()
    {
        var stale = _career.AddSearchResult(0, _career.AddPerson(0, 4000, "Earlier Search", "Search"));
        Interop.OnWatch = watch => After(TimeSpan.FromMilliseconds(40), () =>
        {
            watch.Deliver("PersonList", new InteropListValue(new[] { InteropValue.FromReference(stale) }));
            watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(true));
        });
        var service = NewService();

        var read = service.Search("ada");

        Assert.False(read.Succeeded);
        Assert.Equal("FM's search did not answer. It may not be available at this stage of career creation.", read.Error);
        Assert.Empty(read.Candidates);
    }

    [Fact]
    public void SearchThatFailed_IsAskedOfFmAgain_NotAnsweredFromMemory()
    {
        var service = NewService();
        Assert.False(service.Search("ada").Succeeded);
        _career.SearchFinds("ada", _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor")));

        var retried = service.Search("ada");

        Assert.True(retried.Succeeded);
        Assert.Equal(new[] { 9001 }, retried.Candidates.Select(candidate => candidate.Uid));
    }

    [Fact]
    public void RetryOfATextFmDidNotAnswer_ResetsFmsSearch_WaitsForItToSettle_AndWritesTheTextAgain()
    {
        // FM sends nothing for a text that does not change. Its search is reset first, so the
        // same text is a change again; FM answers the reset with its emptied list.
        var ada = _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor"));
        var writtenAt = new List<TimeSpan>();
        TimeSpan? resetAt = null;
        _career.SearchAnswers("ada", watch =>
        {
            writtenAt.Add(_clock.Read());
            if (resetAt is not null)
            {
                After(TimeSpan.FromMilliseconds(300), () =>
                {
                    watch.Deliver("PersonList", new InteropListValue(new[] { InteropValue.FromReference(ada) }));
                    watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(true));
                });
            }
        });
        Interop.OnEvent = (_, _) =>
        {
            resetAt = _clock.Read();
            var watch = Interop.Watches.Single();
            After(TimeSpan.FromMilliseconds(100), () =>
            {
                watch.Deliver("PersonList", InteropValue.Null);
                watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(true));
            });
        };
        var service = NewService();
        Assert.Equal(
            "FM's search did not answer. It may not be available at this stage of career creation.",
            service.Search("ada").Error);

        var retried = service.Search("ada");

        Assert.True(retried.Succeeded, retried.Error);
        Assert.Equal(new[] { 9001 }, retried.Candidates.Select(candidate => candidate.Uid));
        Assert.Equal(new[] { (SelectionContract.Search.ResetEvent, FakeCareer.Search) }, Interop.Events);
        Assert.Equal(2, writtenAt.Count);

        // Written only once FM had gone quiet after the reset; written at once, the emptied list
        // would have been taken for the text's answer.
        Assert.True(writtenAt[1] - resetAt >= TimeSpan.FromMilliseconds(100) + SearchExchange.FinishedQuiet);
        Assert.False(Interop.Watches.Single().IsDisposed);
    }

    [Fact]
    public void RetryOfATextFmDidNotAnswer_WhenFmSaysNothingToTheReset_WritesAfterTheOpeningPatience()
    {
        var writtenAt = new List<TimeSpan>();
        TimeSpan? resetAt = null;
        _career.SearchAnswers("ada", _ => writtenAt.Add(_clock.Read()));
        Interop.OnEvent = (_, _) => resetAt = _clock.Read();
        var service = NewService();
        Assert.False(service.Search("ada").Succeeded);

        var retried = service.Search("ada");

        // FM still does not answer: a failure again, and never an empty result.
        Assert.Equal(
            "FM's search did not answer. It may not be available at this stage of career creation.",
            retried.Error);
        Assert.Equal(2, writtenAt.Count);
        Assert.True(writtenAt[1] - resetAt >= SearchExchange.OpeningPatience);
        Assert.True(writtenAt[1] - resetAt < SearchExchange.OpeningPatience + TimeSpan.FromMilliseconds(100));
    }

    [Fact]
    public void RetryWhoseResetFmRefuses_StillWritesTheText_AndTheNextRetryResetsAgain()
    {
        var writtenAt = new List<TimeSpan>();
        _career.SearchAnswers("ada", _ => writtenAt.Add(_clock.Read()));
        Interop.EventResult = InteropResult.Failed("FM did not take event 1634760547: boom");
        var service = NewService();
        Assert.False(service.Search("ada").Succeeded);
        var retriedAt = _clock.Read();

        Assert.False(service.Search("ada").Succeeded);
        Assert.False(service.Search("ada").Succeeded);

        // Nothing was reset, so there is nothing of FM's to wait out before the write.
        Assert.Equal(3, writtenAt.Count);
        Assert.Equal(retriedAt, writtenAt[1]);
        Assert.Equal(2, Interop.Events.Count);
    }

    [Fact]
    public void RetryOfATextThatFailedAfterAnotherWasAnswered_ThatFmStaysSilentOn_FailsAgain_AndIsNotAnEmptyResult()
    {
        _career.SearchFinds("ada", _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor")));
        _career.SearchAnswers("bob", watch =>
        {
            if (Interop.Events.Count == 0)
            {
                watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(false));
            }
        });
        Interop.OnEvent = (_, _) =>
        {
            var watch = Interop.Watches.Single();
            After(TimeSpan.FromMilliseconds(100), () =>
            {
                watch.Deliver("PersonList", InteropValue.Null);
                watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(true));
            });
        };
        var service = NewService();
        Assert.True(service.Search("ada").Succeeded);
        Assert.Equal("FM's search did not finish.", service.Search("bob").Error);

        var retried = service.Search("bob");

        Assert.False(retried.Succeeded);
        Assert.Equal(
            "FM's search did not answer. It may not be available at this stage of career creation.",
            retried.Error);
    }

    [Fact]
    public void RetryThatIsOvertakenWhileFmsSearchSettlesAfterTheReset_WritesNothing_AndTheNextTextWaitsForFmToSettle()
    {
        var bob = _career.AddSearchResult(2, _career.AddPerson(41, 9002, "Bob Marsh", "Marsh"));
        var writtenAt = new Dictionary<string, List<TimeSpan>>(StringComparer.Ordinal)
        {
            ["ada"] = new List<TimeSpan>(),
            ["bob"] = new List<TimeSpan>(),
        };
        TimeSpan? resetAt = null;
        _career.SearchAnswers("ada", _ => writtenAt["ada"].Add(_clock.Read()));
        _career.SearchAnswers("bob", watch =>
        {
            writtenAt["bob"].Add(_clock.Read());
            After(TimeSpan.FromMilliseconds(300), () =>
            {
                watch.Deliver("PersonList", new InteropListValue(new[] { InteropValue.FromReference(bob) }));
                watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(true));
            });
        });
        Interop.OnEvent = (_, _) =>
        {
            resetAt = _clock.Read();
            var watch = Interop.Watches.Single();
            After(TimeSpan.FromMilliseconds(200), () =>
            {
                watch.Deliver("PersonList", InteropValue.Null);
                watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(true));
            });
        };
        var service = NewService();
        Assert.False(service.Search("ada").Succeeded);
        using var overtaken = new CancellationTokenSource();
        After(TimeSpan.FromMilliseconds(50), overtaken.Cancel);

        var retried = service.Search("ada", overtaken.Token);
        var next = service.Search("bob", CancellationToken.None);

        Assert.Equal("The search was replaced by a newer one.", retried.Error);
        Assert.Single(writtenAt["ada"]);

        // FM's emptied list arrives after "bob" was asked for; it is waited out before "bob" is written.
        Assert.True(Assert.Single(writtenAt["bob"]) - resetAt >= TimeSpan.FromMilliseconds(200) + SearchExchange.FinishedQuiet);
        Assert.Equal(new[] { 9002 }, next.Candidates.Select(candidate => candidate.Uid));
        Assert.Single(Interop.Events);
    }

    [Fact]
    public void SearchThatWasOvertakenAfterItsWrite_WaitsForFmsAnswerToIt_AndTheNextTextIsSearchedOnTheSameChannels()
    {
        // FM takes a second to answer "ad"; the user has typed on long before. FM does not say
        // which text an answer is for, so the answer to "ad" is waited for before "ada" is written.
        var ada = _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor"));
        _career.SearchAnswers("ad", watch => After(TimeSpan.FromSeconds(1), () =>
        {
            watch.Deliver("PersonList", new InteropListValue(new[] { InteropValue.FromReference(ada) }));
            watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(true));
        }));
        _career.SearchFinds("ada", ada);
        using var overtaken = new CancellationTokenSource();
        var service = NewService();
        After(SearchExchange.OpeningPatience + TimeSpan.FromMilliseconds(200), overtaken.Cancel);

        var first = service.Search("ad", overtaken.Token);
        var waited = _clock.Read();
        var batchesOfTheFirst = Interop.Reads.Count;
        var second = service.Search("ada", CancellationToken.None);

        Assert.False(first.Succeeded);
        Assert.Equal("The search was replaced by a newer one.", first.Error);
        Assert.True(waited >= SearchExchange.OpeningPatience + TimeSpan.FromSeconds(1) + SearchExchange.FinishedQuiet);
        Assert.True(waited < SearchExchange.OpeningPatience + SearchExchange.SilencePatience);

        // Only the game's search was asked for: the people of a text nobody waits for are not read.
        Assert.Equal(1, batchesOfTheFirst);
        Assert.True(second.Succeeded);
        Assert.Equal(new[] { 9001 }, second.Candidates.Select(candidate => candidate.Uid));
        Assert.False(Assert.Single(Interop.Watches).IsDisposed);
        Assert.Empty(Interop.Events);
    }

    [Fact]
    public void ListOfAnOvertakenText_IsNeverTakenForTheNextTextsAnswer()
    {
        // FM's list for "ab" arrives after the user typed "abc". Were "abc" written at once, that
        // list would be the first thing FM sent after its write.
        var ab = _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ab Old", "Old"));
        var abc = _career.AddSearchResult(2, _career.AddPerson(41, 9002, "Abc New", "New"));
        _career.SearchAnswers("ab", watch => After(TimeSpan.FromMilliseconds(150), () =>
        {
            watch.Deliver("PersonList", new InteropListValue(new[] { InteropValue.FromReference(ab) }));
            watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(true));
        }));
        _career.SearchAnswers("abc", watch => After(TimeSpan.FromMilliseconds(400), () =>
        {
            watch.Deliver("PersonList", new InteropListValue(new[] { InteropValue.FromReference(abc) }));
            watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(true));
        }));
        using var overtaken = new CancellationTokenSource();
        var service = NewService();
        After(SearchExchange.OpeningPatience + TimeSpan.FromMilliseconds(100), overtaken.Cancel);

        var first = service.Search("ab", overtaken.Token);
        var second = service.Search("abc", CancellationToken.None);
        var again = service.Search("abc", CancellationToken.None);

        Assert.Equal("The search was replaced by a newer one.", first.Error);
        Assert.Equal(new[] { 9002 }, second.Candidates.Select(candidate => candidate.Uid));
        Assert.Equal(new[] { 9002 }, again.Candidates.Select(candidate => candidate.Uid));
        Assert.Equal(
            new[] { "ab", "abc" },
            Interop.Watches.Single().Writes.Select(write => ((InteropStringValue)write.Value).Value));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TextWhoseSearchWasOvertakenAfterItsWrite_IsAnsweredFromMemory_WhenItIsAskedAgain(bool afterAnAnsweredText)
    {
        // FM answers "ada" once and sends nothing when the same text is written again.
        var ada = _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor"));
        _career.SearchFinds("ad", ada);
        var writes = 0;
        _career.SearchAnswers("ada", watch =>
        {
            if (++writes == 1)
            {
                After(TimeSpan.FromMilliseconds(40), () =>
                {
                    watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(false));
                    watch.Deliver("PersonList", new InteropListValue(new[] { InteropValue.FromReference(ada) }));
                    watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(true));
                });
            }
        });
        var service = NewService();
        if (afterAnAnsweredText)
        {
            Assert.True(service.Search("ad").Succeeded);
        }

        // The user types on while FM is answering, and then comes back to the same text.
        using var overtaken = new CancellationTokenSource();
        After(
            (afterAnAnsweredText ? TimeSpan.Zero : SearchExchange.OpeningPatience) + TimeSpan.FromMilliseconds(100),
            overtaken.Cancel);
        var first = service.Search("ada", overtaken.Token);
        var started = _clock.Read();

        var second = service.Search("ada", CancellationToken.None);

        Assert.Equal("The search was replaced by a newer one.", first.Error);
        Assert.True(second.Succeeded, second.Error);
        Assert.Equal(new[] { 9001 }, second.Candidates.Select(candidate => candidate.Uid));
        Assert.Equal(started, _clock.Read());
        Assert.Equal(1, writes);
    }

    [Fact]
    public void SearchThatWasOvertakenBeforeItsWrite_LeavesTheAnswerFmGaveLastInMemory()
    {
        // "adam" is given up before it is written, so "ada" is still the text FM holds.
        _career.SearchFinds("ada", _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor")));
        using var overtaken = new CancellationTokenSource();
        Action? beforeTheWrite = null;
        var service = new PersonSearchService(
            Interop,
            _directory,
            () =>
            {
                beforeTheWrite?.Invoke();
                return _clock.Read();
            },
            Pause);
        Assert.True(service.Search("ada").Succeeded);

        beforeTheWrite = overtaken.Cancel;
        var given = service.Search("adam", overtaken.Token);
        beforeTheWrite = null;
        var started = _clock.Read();
        var again = service.Search("ada");

        Assert.Equal("The search was replaced by a newer one.", given.Error);
        Assert.Equal(new[] { 9001 }, again.Candidates.Select(candidate => candidate.Uid));
        Assert.Equal(started, _clock.Read());
        Assert.Equal(
            new[] { "ada" },
            Interop.Watches.Single().Writes.Select(write => ((InteropStringValue)write.Value).Value));
    }

    [Fact]
    public void SearchThatWasOvertakenWhileTheChannelsSettle_WritesNothing()
    {
        using var overtaken = new CancellationTokenSource();
        var service = NewService();
        After(TimeSpan.FromMilliseconds(100), overtaken.Cancel);

        var read = service.Search("ada", overtaken.Token);

        Assert.Equal("The search was replaced by a newer one.", read.Error);
        Assert.True(_clock.Read() < SearchExchange.OpeningPatience);
        Assert.Empty(Assert.Single(Interop.Watches).Writes);
    }

    [Fact]
    public void SearchThatWasOvertakenBeforeItStarted_AsksFmNothing()
    {
        using var overtaken = new CancellationTokenSource();
        overtaken.Cancel();

        var read = NewService().Search("ada", overtaken.Token);

        Assert.False(read.Succeeded);
        Assert.Equal("The search was replaced by a newer one.", read.Error);
        Assert.Empty(Interop.Watches);
        Assert.Empty(Interop.Reads);
    }

    [Fact]
    public void SearchThatWasOvertakenWhileItsPeopleAreRead_StopsBetweenTheBatches()
    {
        _career.SearchFinds("ada", _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor")));
        using var overtaken = new CancellationTokenSource();
        var service = NewService();
        var batches = 0;
        Interop.OnRead = _ =>
        {
            // The first batch asks the game for its search; the second is the first of the people.
            if (++batches == 2)
            {
                overtaken.Cancel();
            }
        };

        var read = service.Search("ada", overtaken.Token);

        Assert.False(read.Succeeded);
        Assert.Equal("The search was replaced by a newer one.", read.Error);
        Assert.Equal(2, batches);

        // FM answered that text, so it is still what the open search holds.
        Interop.OnRead = null;
        var again = service.Search("ada", CancellationToken.None);
        Assert.Equal(new[] { 9001 }, again.Candidates.Select(candidate => candidate.Uid));
        Assert.Single(Interop.Watches.Single().Writes);
    }

    [Fact]
    public void ChannelThatCannotBeOpened_FailsTheSearchWithItsError_AndTheNextSearchOpensAgain()
    {
        const string Error = "'PersonList' is not a property of FM.UI.SearchReference in this game build.";
        _career.SearchAnswers("ada", watch => watch.Deliver("PersonList", ChannelAnswer.UnknownProperty("PersonList", "FM.UI.SearchReference")));
        var service = NewService();

        var failed = service.Search("ada");

        Assert.False(failed.Succeeded);
        Assert.Equal(Error, failed.Error);
        Assert.True(Interop.Watches.Single().IsDisposed);

        _career.SearchFinds("ada", _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor")));
        var retried = service.Search("ada");

        Assert.True(retried.Succeeded);
        Assert.Equal(2, Interop.Watches.Count);
        Assert.False(Interop.Watches[1].IsDisposed);
    }

    [Fact]
    public void Close_ClearsFmsSearch_AndReleasesTheWatch_AndALaterSearchReopens()
    {
        _career.SearchFinds("ada", _career.AddSearchResult(1, _career.AddPerson(40, 9001, "Ada Okafor", "Okafor")));
        var service = NewService();
        service.Search("ada");

        service.Close();

        var closed = Interop.Watches.Single();
        Assert.Equal(("Name", InteropValue.FromString(string.Empty)), closed.Writes[^1]);
        Assert.Equal(new[] { (1634760547u, FakeCareer.Search) }, Interop.Events);
        Assert.True(closed.IsDisposed);

        var reopened = service.Search("ada");

        Assert.True(reopened.Succeeded);
        Assert.Equal(new[] { 9001 }, reopened.Candidates.Select(candidate => candidate.Uid));
        Assert.Equal(2, Interop.Watches.Count);
        Assert.False(Interop.Watches[1].IsDisposed);
    }

    [Fact]
    public void Dispose_ClosesTheSearch_AndIsHarmlessWhenNothingIsOpen()
    {
        _career.SearchFinds("ada");
        var unused = NewService();
        unused.Dispose();
        unused.Close();
        Assert.Empty(Interop.Events);

        var service = NewService();
        service.Search("ada");
        service.Dispose();
        service.Dispose();

        Assert.True(Interop.Watches.Single().IsDisposed);
        Assert.Single(Interop.Events);
    }

    [Fact]
    public void Close_WhenFmRefusesTheResetEvent_StillReleasesTheWatch()
    {
        _career.SearchFinds("ada");
        Interop.EventResult = InteropResult.Failed("FM did not take event 1634760547: boom");
        var service = NewService();
        service.Search("ada");

        service.Close();

        Assert.True(Interop.Watches.Single().IsDisposed);
    }

    [Fact]
    public void Search_AfterAnotherGameWasOpened_WatchesThatGamesSearch()
    {
        _career.SearchFinds("ada");
        var service = NewService();
        service.Search("ada");

        var kind = FourCharacterCode.Of("110 ");
        var session = FourCharacterCode.Of("Guid");
        var otherGame = FmReference.Create("FM.UI.GameReference", (kind, 54), (session, 7002));
        var otherSearch = FmReference.Create("FM.UI.SearchReference", (kind, 98), (session, 7002));
        Interop.Game = GameRead.Of(otherGame);
        Interop.Answer(otherGame, "Search", InteropValue.FromReference(otherSearch));

        service.Search("ada");

        Assert.Equal(2, Interop.Watches.Count);
        Assert.True(Interop.Watches[0].IsDisposed);
        Assert.Equal(otherSearch, Interop.Watches[1].Target);

        // The search of a game that is gone is not written to or reset.
        Assert.Equal(new[] { ("Name", InteropValue.FromString("ada")) }, Interop.Watches[0].Writes);
        Assert.Empty(Interop.Events);
    }

    [Fact]
    public void UpdatesFromTheGameThread_RaceTheWaitingWorker_AndTheLastListWins()
    {
        // A real second thread delivers while the worker polls. Time is still the test's own, moved
        // only after the last delivery, so the outcome does not depend on how the threads are scheduled.
        var results = Enumerable.Range(0, 30)
            .Select(index => _career.AddSearchResult(index, _career.AddPerson(index, 9000 + index, "Person " + index, "Person")))
            .ToArray();
        var time = new object();
        Thread? gameThread = null;
        _career.SearchAnswers("per", watch =>
        {
            gameThread = new Thread(() =>
            {
                for (var round = 0; round < 20; round++)
                {
                    for (var count = 1; count <= results.Length; count++)
                    {
                        watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(false));
                        watch.Deliver("PersonList", new InteropListValue(results.Take(count).Select(InteropValue.FromReference).ToArray()));
                        watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(true));
                    }

                    Thread.Yield();
                }

                lock (time)
                {
                    _clock.Advance(SearchExchange.FinishedQuiet);
                }
            });
            gameThread.Start();
        });
        using var service = new PersonSearchService(
            Interop,
            _directory,
            () =>
            {
                lock (time)
                {
                    return _clock.Read();
                }
            },
            step =>
            {
                // Before the text is written the worker waits for FM's answers to opening the
                // channels; the test lets that time pass, and none after.
                lock (time)
                {
                    if (Interop.Watches.Count == 0 || Interop.Watches[0].Writes.Count == 0)
                    {
                        _clock.Advance(step);
                    }
                }

                Thread.Yield();
            });

        var read = service.Search("per");
        gameThread!.Join();

        Assert.True(read.Succeeded);
        Assert.Equal(Enumerable.Range(9000, 30), read.Candidates.Select(candidate => candidate.Uid));
        Assert.Empty(Interop.CallsFromWatchCallbacks);
    }

    [Fact]
    public void Close_FromAnotherThread_EndsAWaitingSearch()
    {
        // The real clock and the real wait: FM never answers, and the plugin unloads meanwhile.
        using var service = new PersonSearchService(Interop, _directory);
        var closer = new Thread(() =>
        {
            while (Interop.Watches.Count == 0 || Interop.Watches[0].Writes.Count == 0)
            {
                Thread.Sleep(1);
            }

            service.Close();
        });
        closer.Start();
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        var read = service.Search("ada");
        closer.Join();

        Assert.False(read.Succeeded);
        Assert.True(stopwatch.Elapsed < SearchExchange.Longest);
        Assert.True(Interop.Watches.Single().IsDisposed);
    }

    private PersonSearchService NewService() => new(Interop, _directory, _clock.Read, Pause);

    /// <summary>The worker's wait, without waiting: time moves on and what the test scheduled for it happens.</summary>
    private void Pause(TimeSpan step)
    {
        _clock.Advance(step);
        foreach (var due in _scheduled.Where(entry => entry.At <= _clock.Read()).ToArray())
        {
            _scheduled.Remove(due);
            due.Run();
        }
    }

    private void After(TimeSpan delay, Action run) => _scheduled.Add((_clock.Read() + delay, run));
}
