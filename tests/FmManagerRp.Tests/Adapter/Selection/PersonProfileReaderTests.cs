using System;
using System.Collections.Generic;
using System.Linq;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.People;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class PersonProfileReaderTests
{
    private const int Uid = 9001;
    private const int Index = 40;

    private readonly FakeCareer _career = new();
    private readonly PersonDirectory _directory = new();
    private readonly PersonaSourceCache _personaSources = new();

    private FakeGameInterop Interop => _career.Interop;

    [Fact]
    public void ReadPerson_WithoutAGame_IsAFailedRead()
    {
        AddAda();
        Interop.Game = GameRead.NoGame();

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.False(read.Succeeded);
        Assert.Null(read.Value);
        Assert.Equal("No game is open in FM.", read.Error);
        Assert.Empty(Interop.Reads);
    }

    [Fact]
    public void ReadPerson_ReadsIdentityTraitsDetailsAndBothHistories()
    {
        var person = AddAda();
        _career.Set(person, "IsRetired", InteropValue.FromBoolean(true));
        _career.Set(person, "IsPersonFemale", InteropValue.FromBoolean(true));
        _career.Set(person, "DateOfBirth", new InteropOpaqueValue("FM.GamePlugin.GameDate", "12.3.1988"));
        _career.Set(person, "Nation", InteropValue.FromReference(_career.Nation(1, "Nigeria")));
        _career.Set(person, "SecondNationalityReference", InteropValue.FromReference(_career.Nation(2, "England")));
        _career.Set(person, "CityOfBirth", InteropValue.FromReference(_career.City(5, "Lagos")));
        _career.Set(person, "Club", InteropValue.FromReference(_career.Club(10, "Ashby Rovers")));
        _career.Set(person, "JobString", InteropValue.FromString("Assistant Manager"));
        var rovers = _career.Team(100, "Ashby Rovers");
        var town = _career.Team(101, "Bexley Town");
        var league = _career.Competition(200, "Northern League");
        _career.Set(person, "CareerStatsPerSeason", new InteropListValue(new InteropValue[]
        {
            FakeCareer.Row(
                ("SeasonYearLong", InteropValue.FromString("2009/10")),
                ("SeasonYear", InteropValue.FromInteger(2009)),
                ("Team", InteropValue.FromReference(town)),
                ("Division", InteropValue.FromReference(league)),
                ("Appearances", InteropValue.FromInteger(31)),
                ("Goals", InteropValue.FromInteger(7))),
            FakeCareer.Row(
                ("SeasonYearLong", InteropValue.FromString("2010/11")),
                ("Team", InteropValue.FromReference(rovers)),
                ("Division", InteropValue.FromReference(league)),
                ("Appearances", InteropValue.FromInteger(12)),
                ("Goals", InteropValue.FromInteger(0))),
        }));
        _career.Set(person, "StaffHistory", new InteropListValue(new InteropValue[]
        {
            FakeCareer.Row(
                ("DateYearsRange", InteropValue.FromString("2019 - 2022")),
                ("Team", InteropValue.FromReference(town)),
                ("ContextJob", InteropValue.FromReference(_career.Job("Coach")))),
            FakeCareer.Row(
                ("DateYearsRange", InteropValue.FromString("2022 - ")),
                ("Team", InteropValue.FromReference(rovers)),
                ("ContextJob", InteropValue.FromReference(_career.Job("Assistant Manager")))),
        }));

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.True(read.Succeeded);
        Assert.Null(read.Error);
        var record = read.Value!;
        Assert.Equal(new PersonIdentity(Uid, "Ada Okafor", "Okafor"), record.Identity);
        Assert.Equal(new PersonTraits(false, false, false, true), record.Traits);
        Assert.Equal(
            new PersonDetails(
                DateOfBirth: "12.3.1988",
                Nationality: "Nigeria",
                SecondNationality: "England",
                CityOfBirth: "Lagos",
                IsFemale: true,
                Job: "Assistant Manager",
                Club: "Ashby Rovers"),
            record.Details);
        Assert.Equal(
            new[]
            {
                new PlayingHistoryEntry("2009/10", "Bexley Town", "Northern League", 31, 7),
                new PlayingHistoryEntry("2010/11", "Ashby Rovers", "Northern League", 12, 0),
            },
            record.History!.Playing);
        Assert.Equal(
            new[]
            {
                new NonPlayingHistoryEntry("2019 - 2022", "Coach", "Bexley Town"),
                new NonPlayingHistoryEntry("2022 - ", "Assistant Manager", "Ashby Rovers"),
            },
            record.History.NonPlaying);
        Assert.Equal(Index, record.RecordHint);
    }

    [Fact]
    public void ReadPerson_AsksFmInTwoBatches_AndKeepsOnlyTheDateNative()
    {
        var person = AddAda();
        var team = _career.Team(100, "Ashby Rovers");
        var league = _career.Competition(200, "Northern League");
        _career.Set(person, "Nation", InteropValue.FromReference(_career.Nation(1, "Nigeria")));
        _career.Set(person, "Club", InteropValue.FromReference(_career.Club(10, "Ashby Rovers")));
        _career.Set(person, "CareerStatsPerSeason", new InteropListValue(Enumerable.Range(0, 15)
            .Select(season => (InteropValue)FakeCareer.Row(
                ("SeasonYear", InteropValue.FromInteger(2000 + season)),
                ("Team", InteropValue.FromReference(team)),
                ("Division", InteropValue.FromReference(league)),
                ("Appearances", InteropValue.FromInteger(season)),
                ("Goals", InteropValue.Null)))
            .ToArray()));

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.Equal(15, read.Value!.History!.Playing.Count);
        Assert.Equal(2, Interop.Reads.Count);
        Assert.Equal(
            new[]
            {
                "CareerStatsPerSeason", "CityOfBirth", "Club", "ContextJob", "DateOfBirth", "IsHuman", "IsPersonFemale",
                "IsRetired", "IsVirtual", "JobString", "Name", "Nation", "Regenerated",
                "SecondNationalityReference", "StaffHistory", "Surname", "UniqueId",
            },
            Interop.Reads[0].Select(request => request.Property).OrderBy(name => name, StringComparer.Ordinal));
        Assert.All(Interop.Reads[0], request => Assert.Equal(person, request.Target));
        Assert.Equal(new[] { "DateOfBirth" }, Interop.Reads[0].Where(request => request.KeepNative).Select(request => request.Property));

        // Each object is named once, however many rows point at it.
        Assert.Equal(4, Interop.Reads[1].Count);
        Assert.All(Interop.Reads[1], request => Assert.Equal("Name", request.Property));
        Assert.All(Interop.Reads[1], request => Assert.False(request.KeepNative));
    }

    [Fact]
    public void ReadPerson_WithoutTraceProbes_AsksOnlyWhatItUses()
    {
        AddAda();

        NewReader().ReadPerson(Uid, Index);

        Assert.DoesNotContain(
            Interop.Reads.SelectMany(batch => batch),
            request => SelectionContract.Person.TraceProbes.Contains(request.Property));
    }

    [Fact]
    public void ReadPerson_WithTraceProbes_AsksThemOfThePerson_SoTheirAnswersReachTheTrace()
    {
        var person = AddAda();

        new PersonProfileReader(Interop, _directory, _personaSources, SelectionContract.Person.TraceProbes)
            .ReadPerson(Uid, Index);

        var asked = Interop.Reads[0].Where(request => SelectionContract.Person.TraceProbes.Contains(request.Property)).ToArray();
        Assert.Equal(
            SelectionContract.Person.TraceProbes.OrderBy(name => name, StringComparer.Ordinal),
            asked.Select(request => request.Property).OrderBy(name => name, StringComparer.Ordinal));
        Assert.All(asked, request => Assert.Equal(person, request.Target));
        Assert.All(asked, request => Assert.False(request.KeepNative));
    }

    [Fact]
    public void TraceProbe_WhateverFmAnswersToIt_ChangesNothingAboutTheRecord()
    {
        var person = AddAda();
        _career.Set(person, "Nation", InteropValue.FromReference(_career.Nation(1, "Nigeria")));
        _career.Set(person, "CareerStatsPerSeason", new InteropListValue(new InteropValue[]
        {
            FakeCareer.Row(
                ("SeasonYearLong", InteropValue.FromString("2013/14")),
                ("Appearances", InteropValue.FromInteger(9)),
                ("Goals", InteropValue.FromInteger(2))),
        }));
        var withoutProbes = NewReader().ReadPerson(Uid, Index);

        // One probe each: unanswered (never scripted), failed, unknown in this build, empty, and answered.
        _career.Set(person, "JobHistory", ChannelAnswer.Failed("FM did not answer in time."));
        _career.Set(person, "ManagerHistory", ChannelAnswer.UnknownProperty("ManagerHistory", "FM.UI.PersonReference"));
        _career.Set(person, "CareerStatsPerSeasonLeagueOnly", InteropValue.Null);
        _career.Set(person, "NationOfBirth", InteropValue.FromReference(_career.Nation(2, "England")));
        var withProbes = new PersonProfileReader(Interop, _directory, _personaSources, SelectionContract.Person.TraceProbes)
            .ReadPerson(Uid, Index);

        Assert.True(withProbes.Succeeded);
        Assert.Null(withProbes.Error);
        Assert.Equal(withoutProbes.Value!.Identity, withProbes.Value!.Identity);
        Assert.Equal(withoutProbes.Value.Traits, withProbes.Value.Traits);
        Assert.Equal(withoutProbes.Value.Details, withProbes.Value.Details);
        Assert.Equal(withoutProbes.Value.History!.Playing, withProbes.Value.History!.Playing);
        Assert.Equal(withoutProbes.Value.History.NonPlaying, withProbes.Value.History.NonPlaying);
        Assert.Equal(withoutProbes.Value.RecordHint, withProbes.Value.RecordHint);
    }

    [Fact]
    public void ReadPerson_PrefersWhereTheDirectorySawThePerson_OverTheRecordHint()
    {
        var person = AddAda();
        _directory.Remember(Uid, person);

        var read = NewReader().ReadPerson(Uid, recordHint: 77);

        Assert.True(read.Succeeded);
        Assert.Equal(Uid, read.Value!.Identity.Uid);
        Assert.Equal(Index, read.Value.RecordHint);
        Assert.All(Interop.Reads.SelectMany(batch => batch), request => Assert.NotEqual(FakeCareer.PersonAt(77), request.Target));
    }

    [Fact]
    public void ReadPerson_WithoutADirectoryEntry_LooksAtTheRecordHint_AndRemembersThePerson()
    {
        var person = AddAda();

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.True(read.Succeeded);
        Assert.Equal(Index, read.Value!.RecordHint);
        Assert.True(_directory.TryGet(Uid, out var remembered));
        Assert.Equal(person, remembered);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1)]
    [InlineData(0x0100_0000)]
    public void ReadPerson_ThatCannotBeResolvedAtAll_IsNotFound_AndReadsNothing(int? recordHint)
    {
        AddAda();

        var read = NewReader().ReadPerson(Uid, recordHint);

        AssertNotFound(read, "Person 9001 does not resolve in the live career.");
        Assert.Empty(Interop.Reads);
    }

    [Fact]
    public void ReadPerson_WhenTheRecordHoldsAnotherPerson_IsNotFound()
    {
        _career.AddEmptyProfile(_career.AddPerson(Index, uid: 9002, "Bob Marsh", "Marsh"));

        var read = NewReader().ReadPerson(Uid, Index);

        AssertNotFound(read, "Person 9001 resolved to another record.");
        Assert.Null(_personaSources.TryGet(Uid));
        Assert.False(_directory.TryGet(Uid, out _));
    }

    [Fact]
    public void ReadPerson_WhenTheDirectoryEntryHoldsAnotherPerson_ForgetsTheEntry()
    {
        var other = _career.AddPerson(Index, uid: 9002, "Bob Marsh", "Marsh");
        _career.AddEmptyProfile(other);
        _directory.Remember(Uid, other);

        var read = NewReader().ReadPerson(Uid, recordHint: null);

        AssertNotFound(read, "Person 9001 resolved to another record.");
        Assert.False(_directory.TryGet(Uid, out _));
    }

    [Fact]
    public void ReadPerson_WhenTheDirectoryEntryIsStale_StillFindsThePersonAtTheRecordHint()
    {
        // A pending operation is abandoned on "not found", so the hint is tried before saying so.
        var other = _career.AddPerson(41, uid: 9002, "Bob Marsh", "Marsh");
        _career.AddEmptyProfile(other);
        _directory.Remember(Uid, other);
        var person = AddAda();

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.True(read.Succeeded);
        Assert.Equal(new PersonIdentity(Uid, "Ada Okafor", "Okafor"), read.Value!.Identity);
        Assert.True(_directory.TryGet(Uid, out var remembered));
        Assert.Equal(person, remembered);
    }

    [Fact]
    public void ReadPerson_WhenThereIsNoRecordAtTheHint_IsNotFound()
    {
        _career.Set(FakeCareer.PersonAt(Index), "UniqueId", ChannelAnswer.Null);

        var read = NewReader().ReadPerson(Uid, Index);

        AssertNotFound(read, "Person 9001 does not resolve in the live career.");
    }

    [Theory]
    [InlineData("unanswered")]
    [InlineData("failed")]
    [InlineData("unknown property")]
    [InlineData("invalid")]
    [InlineData("text")]
    [InlineData("zero")]
    public void ReadPerson_WhenTheUniqueIdCannotBeRead_IsAFailedRead_NeverNotFound(string shape)
    {
        var person = AddAda();
        _directory.Remember(Uid, person);
        _career.Set(person, "UniqueId", shape switch
        {
            "unanswered" => ChannelAnswer.Unanswered("UniqueId"),
            "failed" => ChannelAnswer.Failed("FM did not answer in time."),
            "unknown property" => ChannelAnswer.UnknownProperty("UniqueId", "FM.UI.PersonReference"),
            "invalid" => ChannelAnswer.Of(new InteropInvalidValue("FM's value could not be read: boom")),
            "text" => ChannelAnswer.Of(InteropValue.FromString("9001")),
            _ => ChannelAnswer.Of(InteropValue.FromInteger(0)),
        });

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.False(read.Succeeded);
        Assert.Null(read.Value);
        Assert.Contains("'UniqueId'", read.Error, StringComparison.Ordinal);

        // Unknown says nothing about where the person is.
        Assert.True(_directory.TryGet(Uid, out _));
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("Surname")]
    [InlineData("IsVirtual")]
    [InlineData("Regenerated")]
    [InlineData("IsRetired")]
    public void ReadPerson_WithUnreadableIdentityOrTraits_IsAFailedReadThatNamesTheMember(string member)
    {
        var person = AddAda();
        _career.Set(person, member, InteropValue.Null);

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.False(read.Succeeded);
        Assert.Null(read.Value);
        Assert.Contains($"'{member}'", read.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadPerson_IsHuman_MayBeEmpty_ButNothingElseThanABoolean()
    {
        var person = AddAda();
        var reader = NewReader();

        _career.Set(person, "IsHuman", InteropValue.Null);
        Assert.False(reader.ReadPerson(Uid, Index).Value!.Traits!.IsHumanManaged);

        _career.Set(person, "IsHuman", InteropValue.FromBoolean(true));
        Assert.True(reader.ReadPerson(Uid, Index).Value!.Traits!.IsHumanManaged);

        _career.Set(person, "IsHuman", InteropValue.FromString("yes"));
        var unreadable = reader.ReadPerson(Uid, Index);
        Assert.False(unreadable.Succeeded);
        Assert.Contains("'IsHuman'", unreadable.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("CareerStatsPerSeason")]
    [InlineData("StaffHistory")]
    public void EmptyHistory_IsAValidEmptyList(string member)
    {
        var person = AddAda();
        var reader = NewReader();

        _career.Set(person, member, ChannelAnswer.Null);
        var fromNull = reader.ReadPerson(Uid, Index);
        _career.Set(person, member, new InteropListValue(Array.Empty<InteropValue>()));
        var fromEmptyList = reader.ReadPerson(Uid, Index);

        foreach (var read in new[] { fromNull, fromEmptyList })
        {
            Assert.True(read.Succeeded);
            Assert.NotNull(read.Value!.History);
            Assert.Empty(read.Value.History!.Playing);
            Assert.Empty(read.Value.History.NonPlaying);
        }
    }

    [Theory]
    [InlineData("CareerStatsPerSeason", "unanswered")]
    [InlineData("CareerStatsPerSeason", "failed")]
    [InlineData("CareerStatsPerSeason", "unknown property")]
    [InlineData("CareerStatsPerSeason", "invalid")]
    [InlineData("CareerStatsPerSeason", "not a list")]
    [InlineData("CareerStatsPerSeason", "row is no record")]
    [InlineData("StaffHistory", "unanswered")]
    [InlineData("StaffHistory", "failed")]
    [InlineData("StaffHistory", "unknown property")]
    [InlineData("StaffHistory", "invalid")]
    [InlineData("StaffHistory", "not a list")]
    [InlineData("StaffHistory", "row is no record")]
    public void UnreadableHistory_IsAFailedReadThatNamesTheMember_NeverAnEmptyHistory(string member, string shape)
    {
        var person = AddAda();
        _career.Set(person, member, shape switch
        {
            "unanswered" => ChannelAnswer.Unanswered(member),
            "failed" => ChannelAnswer.Failed("FM did not answer in time."),
            "unknown property" => ChannelAnswer.UnknownProperty(member, "FM.UI.PersonReference"),
            "invalid" => ChannelAnswer.Of(new InteropInvalidValue("FM's value could not be read: boom")),
            "not a list" => ChannelAnswer.Of(InteropValue.FromString("history")),
            _ => ChannelAnswer.Of(new InteropListValue(new[] { InteropValue.FromInteger(1) })),
        });

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.False(read.Succeeded);
        Assert.Null(read.Value);
        Assert.Contains($"'{member}'", read.Error, StringComparison.Ordinal);
        Assert.Null(_personaSources.TryGet(Uid));
    }

    [Theory]
    [InlineData("CareerStatsPerSeason", "playing")]
    [InlineData("StaffHistory", "non-playing")]
    public void HistoryOfWhichOnlyTheFirstRowsWereCopied_IsUnreadable_AndNeverSilentlyCut(string member, string history)
    {
        var person = AddAda();
        var row = member == "CareerStatsPerSeason"
            ? FakeCareer.Row(
                ("SeasonYearLong", InteropValue.FromString("2013/14")),
                ("Appearances", InteropValue.FromInteger(9)),
                ("Goals", InteropValue.FromInteger(2)))
            : FakeCareer.Row(("DateYearsRange", InteropValue.FromString("2016 - 2018")));
        _career.Set(person, member, new InteropListValue(Enumerable.Repeat<InteropValue>(row, 256).ToArray(), totalCount: 300));

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.False(read.Succeeded);
        Assert.Null(read.Value);
        Assert.Equal(
            $"The {history} history of person 9001 ('{member}') could not be read: "
            + "FM's history has 300 rows, more than the adapter reads.",
            read.Error);
    }

    [Theory]
    [InlineData("no season")]
    [InlineData("no appearances")]
    [InlineData("no goals")]
    [InlineData("appearances are text")]
    [InlineData("goals are invalid")]
    public void PlayingRowThatLacksARequiredMember_MakesThePlayingHistoryUnreadable(string shape)
    {
        var members = new Dictionary<string, InteropValue>(StringComparer.Ordinal)
        {
            ["SeasonYearLong"] = InteropValue.FromString("2009/10"),
            ["Appearances"] = InteropValue.FromInteger(31),
            ["Goals"] = InteropValue.FromInteger(7),
        };
        switch (shape)
        {
            case "no season":
                members.Remove("SeasonYearLong");
                break;
            case "no appearances":
                members.Remove("Appearances");
                break;
            case "no goals":
                members.Remove("Goals");
                break;
            case "appearances are text":
                members["Appearances"] = InteropValue.FromString("31");
                break;
            default:
                members["Goals"] = new InteropInvalidValue("FM's number could not be read.");
                break;
        }

        var person = AddAda();
        _career.Set(person, "CareerStatsPerSeason", new InteropListValue(new InteropValue[] { new InteropRecordValue(members) }));

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.False(read.Succeeded);
        Assert.Contains("'CareerStatsPerSeason'", read.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void NonPlayingRowWithoutItsPeriod_MakesTheNonPlayingHistoryUnreadable()
    {
        var person = AddAda();
        _career.Set(person, "StaffHistory", new InteropListValue(new InteropValue[]
        {
            FakeCareer.Row(("Team", InteropValue.FromReference(_career.Team(100, "Ashby Rovers")))),
        }));

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.False(read.Succeeded);
        Assert.Contains("'StaffHistory'", read.Error, StringComparison.Ordinal);
        Assert.Contains("'DateYearsRange'", read.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void PlayingRow_FallsBackAsFmsRowsRequire()
    {
        var person = AddAda();
        var unnamedTeam = FakeCareer.Record("FM.UI.TeamReference", 24, 555);
        var unnamedDivision = FakeCareer.Record("FM.UI.CompReference", 25, 556);
        _career.Set(unnamedTeam, "Name", InteropValue.Null);
        _career.Set(unnamedDivision, "Name", InteropValue.FromString(string.Empty));
        _career.Set(person, "CareerStatsPerSeason", new InteropListValue(new InteropValue[]
        {
            // No long season: the year stands in, as its plain number.
            FakeCareer.Row(
                ("SeasonYear", InteropValue.FromInteger(2011)),
                ("Name", InteropValue.FromString("Bexley Town")),
                ("Appearances", InteropValue.Null),
                ("Goals", InteropValue.Null)),

            // An empty long season is no season either.
            FakeCareer.Row(
                ("SeasonYearLong", InteropValue.FromString(string.Empty)),
                ("SeasonYear", InteropValue.FromString("2012")),
                ("Team", InteropValue.Null),
                ("Division", InteropValue.Null),
                ("Appearances", InteropValue.FromInteger(3)),
                ("Goals", InteropValue.FromInteger(1))),

            // A team FM has no name for: the row's own text stands in here too.
            FakeCareer.Row(
                ("SeasonYearLong", InteropValue.FromString("2013/14")),
                ("Team", InteropValue.FromReference(unnamedTeam)),
                ("Name", InteropValue.FromString("Cray Athletic")),
                ("Appearances", InteropValue.FromInteger(9)),
                ("Goals", InteropValue.FromInteger(2))),

            // And without either, the club is blank.
            FakeCareer.Row(
                ("SeasonYearLong", InteropValue.FromString("2014/15")),
                ("Team", InteropValue.FromReference(unnamedTeam)),
                ("Division", InteropValue.FromReference(unnamedDivision)),
                ("Appearances", InteropValue.FromInteger(4)),
                ("Goals", InteropValue.FromInteger(0))),
        }));

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.Equal(
            new[]
            {
                new PlayingHistoryEntry("2011", "Bexley Town", string.Empty, 0, 0),
                new PlayingHistoryEntry("2012", string.Empty, string.Empty, 3, 1),
                new PlayingHistoryEntry("2013/14", "Cray Athletic", string.Empty, 9, 2),
                new PlayingHistoryEntry("2014/15", string.Empty, string.Empty, 4, 0),
            },
            read.Value!.History!.Playing);
    }

    [Fact]
    public void NonPlayingRow_WithoutAJobOrANamedTeam_HasBlankRoleAndClub()
    {
        var person = AddAda();
        var silentJob = FmReference.Create("FM.UI.JobReference", (FourCharacterCode.Of("110 "), 60));
        var unnamedTeam = FakeCareer.Record("FM.UI.TeamReference", 24, 555);
        _career.Set(silentJob, "JobString", InteropValue.Null);
        _career.Set(unnamedTeam, "Name", InteropValue.Null);
        _career.Set(person, "StaffHistory", new InteropListValue(new InteropValue[]
        {
            FakeCareer.Row(("DateYearsRange", InteropValue.FromString("2015 - 2016"))),
            FakeCareer.Row(
                ("DateYearsRange", InteropValue.FromString("2016 - 2018")),
                ("Team", InteropValue.Null),
                ("ContextJob", InteropValue.FromReference(silentJob))),
            FakeCareer.Row(
                ("DateYearsRange", InteropValue.FromString("2018 - 2019")),
                ("Team", InteropValue.FromReference(unnamedTeam))),
        }));

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.Equal(
            new[]
            {
                new NonPlayingHistoryEntry("2015 - 2016", string.Empty, string.Empty),
                new NonPlayingHistoryEntry("2016 - 2018", string.Empty, string.Empty),
                new NonPlayingHistoryEntry("2018 - 2019", string.Empty, string.Empty),
            },
            read.Value!.History!.NonPlaying);
    }

    [Theory]
    [InlineData("Team", "unanswered")]
    [InlineData("Team", "failed")]
    [InlineData("Team", "invalid")]
    [InlineData("Division", "unanswered")]
    [InlineData("Division", "failed")]
    public void PlayingRow_WhoseTeamOrDivisionNameWasNotAnswered_MakesThePlayingHistoryUnreadable_NotBlank(
        string member,
        string shape)
    {
        // A blank club read where the capture had a name would count as a changed original.
        var person = AddAda();
        var named = member == "Team"
            ? FakeCareer.Record("FM.UI.TeamReference", 24, 555)
            : FakeCareer.Record("FM.UI.CompReference", 25, 556);
        var reason = AnswerWithout(named, "Name", shape);
        _career.Set(person, "CareerStatsPerSeason", new InteropListValue(new InteropValue[]
        {
            FakeCareer.Row(
                ("SeasonYearLong", InteropValue.FromString("2013/14")),
                (member, InteropValue.FromReference(named)),
                ("Name", InteropValue.FromString("Cray Athletic")),
                ("Appearances", InteropValue.FromInteger(9)),
                ("Goals", InteropValue.FromInteger(2))),
        }));

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.False(read.Succeeded);
        Assert.Null(read.Value);
        Assert.Equal(
            $"The playing history of person 9001 ('CareerStatsPerSeason') could not be read: "
            + $"'Name' of a {named.TypeName} could not be read: {reason}",
            read.Error);
        Assert.False(_directory.TryGet(Uid, out _));
    }

    [Theory]
    [InlineData("Team", "unanswered")]
    [InlineData("Team", "failed")]
    [InlineData("ContextJob", "unanswered")]
    [InlineData("ContextJob", "failed")]
    [InlineData("ContextJob", "invalid")]
    public void NonPlayingRow_WhoseTeamOrJobNameWasNotAnswered_MakesTheNonPlayingHistoryUnreadable_NotBlank(
        string member,
        string shape)
    {
        var person = AddAda();
        var named = member == "Team"
            ? FakeCareer.Record("FM.UI.TeamReference", 24, 555)
            : FmReference.Create("FM.UI.JobReference", (FourCharacterCode.Of("110 "), 60));
        var property = member == "Team" ? "Name" : "JobString";
        var reason = AnswerWithout(named, property, shape);
        _career.Set(person, "StaffHistory", new InteropListValue(new InteropValue[]
        {
            FakeCareer.Row(
                ("DateYearsRange", InteropValue.FromString("2016 - 2018")),
                (member, InteropValue.FromReference(named))),
        }));

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.False(read.Succeeded);
        Assert.Null(read.Value);
        Assert.Equal(
            $"The non-playing history of person 9001 ('StaffHistory') could not be read: "
            + $"'{property}' of a {named.TypeName} could not be read: {reason}",
            read.Error);
    }

    [Theory]
    [InlineData("Nation", "FM.UI.NationReference", "unanswered")]
    [InlineData("Nation", "FM.UI.NationReference", "failed")]
    [InlineData("SecondNationalityReference", "FM.UI.NationReference", "unanswered")]
    [InlineData("SecondNationalityReference", "FM.UI.NationReference", "failed")]
    [InlineData("CityOfBirth", "FM.UI.CityReference", "unanswered")]
    [InlineData("CityOfBirth", "FM.UI.CityReference", "failed")]
    [InlineData("Club", "FM.UI.ClubReference", "unanswered")]
    [InlineData("Club", "FM.UI.ClubReference", "failed")]
    [InlineData("Club", "FM.UI.ClubReference", "invalid")]
    public void Detail_WhoseNameWasNotAnswered_MakesThePersonUnreadable_NotBlank(string member, string typeName, string shape)
    {
        var person = AddAda();
        var named = FakeCareer.Record(typeName, 10, 99);
        var reason = AnswerWithout(named, "Name", shape);
        _career.Set(person, member, InteropValue.FromReference(named));

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.False(read.Succeeded);
        Assert.Null(read.Value);
        Assert.Equal($"Person 9001 could not be read. 'Name' of a {typeName} could not be read: {reason}", read.Error);
    }

    [Theory]
    [InlineData("unanswered")]
    [InlineData("failed")]
    public void Job_WhoseTextWasNotAnswered_MakesThePersonUnreadable_NotBlank(string shape)
    {
        var person = AddAda();
        var job = FmReference.Create("FM.UI.JobReference", (FourCharacterCode.Of("110 "), 60));
        var reason = AnswerWithout(job, "JobString", shape);
        _career.Set(person, "ContextJob", InteropValue.FromReference(job));

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.False(read.Succeeded);
        Assert.Equal($"Person 9001 could not be read. 'JobString' of a FM.UI.JobReference could not be read: {reason}", read.Error);
    }

    [Fact]
    public void Details_ThatFmDoesNotSupply_AreNull_AndNeverAnError()
    {
        var person = AddAda();
        var unnamedNation = FakeCareer.Record("FM.UI.NationReference", 10, 99);
        _career.Set(unnamedNation, "Name", InteropValue.Null);
        _career.Set(person, "Nation", InteropValue.FromReference(unnamedNation));
        _career.Set(person, "CityOfBirth", ChannelAnswer.Unanswered("CityOfBirth"));
        _career.Set(person, "IsPersonFemale", ChannelAnswer.Failed("FM did not answer in time."));
        _career.Set(person, "DateOfBirth", new InteropInvalidValue("FM's value could not be read: boom"));
        _career.Set(person, "JobString", InteropValue.FromString(string.Empty));

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.True(read.Succeeded);
        Assert.Equal(new PersonDetails(), read.Value!.Details);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IsFemale_IsFmsOwnFlag(bool isFemale)
    {
        var person = AddAda();
        _career.Set(person, "IsPersonFemale", InteropValue.FromBoolean(isFemale));

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.Equal(isFemale, read.Value!.Details!.IsFemale);
    }

    [Fact]
    public void IsFemale_ThatFmAnswersWithAnotherKindOfValue_IsUnknown()
    {
        var person = AddAda();
        _career.Set(person, "IsPersonFemale", InteropValue.FromInteger(1));

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.True(read.Succeeded);
        Assert.Null(read.Value!.Details!.IsFemale);
    }

    [Fact]
    public void DateOfBirth_IsTheValuesOwnText()
    {
        var person = AddAda();
        var reader = NewReader();

        _career.Set(person, "DateOfBirth", InteropValue.FromString("12/03/1988"));
        Assert.Equal("12/03/1988", reader.ReadPerson(Uid, Index).Value!.Details!.DateOfBirth);

        _career.Set(person, "DateOfBirth", new InteropOpaqueValue("FM.GamePlugin.GameDate", "12.3.1988"));
        Assert.Equal("12.3.1988", reader.ReadPerson(Uid, Index).Value!.Details!.DateOfBirth);

        _career.Set(person, "DateOfBirth", InteropValue.FromInteger(260636672));
        Assert.Equal("260636672", reader.ReadPerson(Uid, Index).Value!.Details!.DateOfBirth);
    }

    [Fact]
    public void Job_FallsBackToTheContextJob_WhenThePersonHasNoJobText()
    {
        var person = AddAda();
        _career.Set(person, "ContextJob", InteropValue.FromReference(_career.Job("Sporting Director")));

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.Equal("Sporting Director", read.Value!.Details!.Job);
    }

    [Fact]
    public void Job_ThatArrivesAsARecord_IsReadFromTheRecord_WithoutAskingFmAgain()
    {
        // FM's job class is no interop reference, so a job can reach the adapter as a record of its properties.
        var person = AddAda();
        _career.Set(person, "ContextJob", FakeCareer.Row(
            ("JobString", InteropValue.FromString("Sporting Director")),
            ("SortValue", InteropValue.FromInteger(3))));
        _career.Set(person, "StaffHistory", new InteropListValue(new InteropValue[]
        {
            FakeCareer.Row(
                ("DateYearsRange", InteropValue.FromString("2019 - 2022")),
                ("ContextJob", FakeCareer.Row(("JobString", InteropValue.FromString("Entraîneur adjoint"))))),
            FakeCareer.Row(
                ("DateYearsRange", InteropValue.FromString("2022 - ")),
                ("ContextJob", FakeCareer.Row(("SortValue", InteropValue.FromInteger(1))))),
        }));

        var read = NewReader().ReadPerson(Uid, Index);

        Assert.Equal("Sporting Director", read.Value!.Details!.Job);
        Assert.Equal(
            new[]
            {
                new NonPlayingHistoryEntry("2019 - 2022", "Entraîneur adjoint", string.Empty),
                new NonPlayingHistoryEntry("2022 - ", string.Empty, string.Empty),
            },
            read.Value.History!.NonPlaying);
        Assert.Single(Interop.Reads);
    }

    [Fact]
    public void ReadPerson_RemembersThePersonaSource_WithFmsOwnDate()
    {
        var person = AddAda();
        var native = new object();
        var date = new InteropOpaqueValue("FM.GamePlugin.GameDate", "12.3.1988");
        _career.Set(person, "DateOfBirth", ChannelAnswer.Of(date, native));
        _career.Set(person, "IsPersonFemale", InteropValue.FromBoolean(true));

        NewReader().ReadPerson(Uid, Index);

        var source = _personaSources.TryGet(Uid);
        Assert.NotNull(source);
        Assert.Equal(Uid, source!.Uid);
        Assert.Equal(date, source.DateOfBirth);
        Assert.Same(native, source.DateOfBirthNative);
    }

    [Fact]
    public void PersonaSource_OfAPersonWithoutADate_SaysSo()
    {
        AddAda();

        NewReader().ReadPerson(Uid, Index);

        var source = _personaSources.TryGet(Uid);
        Assert.NotNull(source);
        Assert.Null(source!.DateOfBirth);
        Assert.Null(source.DateOfBirthNative);
    }

    [Fact]
    public void UnicodeText_IsPreservedExactly_InNamesDetailsAndHistory()
    {
        const string Name = "Ádám Sźymański-Þórsson";
        const string Decomposed = "Sz\u0301yman\u0301ski";
        const string Club = "Fußballclub Ørsted 李小龍 𝔉";
        const string Division = "Ligue 1 – Championnat de Côte d’Ivoire";
        const string Role = "Entraîneur adjoint · Тренер";
        const string Period = "2019 – 2022";
        var person = _career.AddPerson(Index, Uid, Name, Decomposed);
        _career.AddEmptyProfile(person);
        _career.Set(person, "Nation", InteropValue.FromReference(_career.Nation(1, "Magyarország")));
        _career.Set(person, "CityOfBirth", InteropValue.FromReference(_career.City(5, "Győr")));
        _career.Set(person, "Club", InteropValue.FromReference(_career.Club(10, Club)));
        _career.Set(person, "JobString", InteropValue.FromString(Role));
        _career.Set(person, "CareerStatsPerSeason", new InteropListValue(new InteropValue[]
        {
            FakeCareer.Row(
                ("SeasonYearLong", InteropValue.FromString("2009/10")),
                ("Team", InteropValue.FromReference(_career.Team(100, Club))),
                ("Division", InteropValue.FromReference(_career.Competition(200, Division))),
                ("Appearances", InteropValue.FromInteger(1)),
                ("Goals", InteropValue.FromInteger(0))),
        }));
        _career.Set(person, "StaffHistory", new InteropListValue(new InteropValue[]
        {
            FakeCareer.Row(
                ("DateYearsRange", InteropValue.FromString(Period)),
                ("Team", InteropValue.FromReference(_career.Team(100, Club))),
                ("ContextJob", InteropValue.FromReference(_career.Job(Role)))),
        }));

        var record = NewReader().ReadPerson(Uid, Index).Value!;

        Assert.Equal(Name, record.Identity.Name);
        Assert.Equal(Decomposed, record.Identity.Surname);
        Assert.NotEqual("Sźymański", record.Identity.Surname);
        Assert.Equal("Magyarország", record.Details!.Nationality);
        Assert.Equal("Győr", record.Details.CityOfBirth);
        Assert.Equal(Club, record.Details.Club);
        Assert.Equal(Role, record.Details.Job);
        Assert.Equal(new PlayingHistoryEntry("2009/10", Club, Division, 1, 0), Assert.Single(record.History!.Playing));
        Assert.Equal(new NonPlayingHistoryEntry(Period, Role, Club), Assert.Single(record.History.NonPlaying));
    }

    [Fact]
    public void PeopleWithTheSameName_AreReadByUniqueId()
    {
        var first = _career.AddPerson(40, 9001, "John Smith", "Smith");
        _career.AddEmptyProfile(first);
        _career.Set(first, "Club", InteropValue.FromReference(_career.Club(10, "Ashby Rovers")));
        var second = _career.AddPerson(41, 9002, "John Smith", "Smith");
        _career.AddEmptyProfile(second);
        _career.Set(second, "Club", InteropValue.FromReference(_career.Club(11, "Bexley Town")));
        var reader = NewReader();

        var readFirst = reader.ReadPerson(9001, 40).Value!;
        var readSecond = reader.ReadPerson(9002, 41).Value!;

        Assert.Equal(readFirst.Identity.Name, readSecond.Identity.Name);
        Assert.NotEqual(readFirst.Identity, readSecond.Identity);
        Assert.Equal("Ashby Rovers", readFirst.Details!.Club);
        Assert.Equal("Bexley Town", readSecond.Details!.Club);
        Assert.False(PersonRecordComparer.KeepsIdentityAndHistoryOf(readFirst, readSecond));
    }

    private PersonProfileReader NewReader() => new(Interop, _directory, _personaSources);

    /// <summary>Makes FM not answer a property in the given way, and returns the reason the reader should give.</summary>
    private string AnswerWithout(FmReference target, string property, string shape)
    {
        switch (shape)
        {
            case "unanswered":
                _career.Set(target, property, ChannelAnswer.Unanswered(property));
                return $"FM did not answer the read of '{property}'.";
            case "failed":
                _career.Set(target, property, ChannelAnswer.Failed("FM did not answer in time."));
                return "FM did not answer in time.";
            case "invalid":
                _career.Set(target, property, new InteropInvalidValue("FM's value could not be read: boom"));
                return "FM's value could not be read: boom";
            default:
                throw new ArgumentOutOfRangeException(nameof(shape), shape, "Unknown way of not answering.");
        }
    }

    /// <summary>A readable person at the record index, with every history and detail empty.</summary>
    private FmReference AddAda()
    {
        var person = _career.AddPerson(Index, Uid, "Ada Okafor", "Okafor");
        _career.AddEmptyProfile(person);
        return person;
    }

    private static void AssertNotFound(CreationReadResult<PersonRecord> read, string error)
    {
        // The read worked and the career has no such person: not a failure.
        Assert.True(read.Succeeded);
        Assert.Null(read.Value);
        Assert.Equal(error, read.Error);
    }
}
