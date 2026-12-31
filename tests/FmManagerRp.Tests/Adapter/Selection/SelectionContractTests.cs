using System;
using System.Linq;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Core.Creation;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class SelectionContractTests
{
    [Fact]
    public void SupportedBuild_IsTheBuildTheFactsWereEstablishedOn()
    {
        Assert.Equal("27.2.1+2536568", SelectionContract.SupportedGameBuild);
        Assert.Equal(new[] { "27.2.1+2536568" }, SelectionContract.SupportedGameBuilds);
    }

    [Fact]
    public void RequiredTypes_AreTheReferenceClassesTheReadsUse()
    {
        Assert.Equal(
            new[]
            {
                "FM.UI.CityReference",
                "FM.UI.ClubReference",
                "FM.UI.CompReference",
                "FM.UI.GameReference",
                "FM.UI.JobReference",
                "FM.UI.NationReference",
                "FM.UI.PersonReference",
                "FM.UI.SearchReference",
                "FM.UI.SearchResultReference",
                "FM.UI.TeamReference",
            },
            SelectionContract.RequiredTypes.OrderBy(type => type, StringComparer.Ordinal));
    }

    [Fact]
    public void RequiredMembers_BelongToRequiredTypes_AndAreListedOnce()
    {
        Assert.All(
            SelectionContract.RequiredMembers,
            member => Assert.Contains(member.TypeName, SelectionContract.RequiredTypes));
        Assert.Equal(SelectionContract.RequiredMembers.Count, SelectionContract.RequiredMembers.Distinct().Count());
        Assert.All(SelectionContract.RequiredTypes, type =>
            Assert.Contains(SelectionContract.RequiredMembers, member => member.TypeName == type));
    }

    [Theory]
    [InlineData("FM.UI.GameReference", "Search")]
    [InlineData("FM.UI.GameReference", "GameCurrentManager")]
    [InlineData("FM.UI.SearchReference", "Name")]
    [InlineData("FM.UI.SearchReference", "PersonList")]
    [InlineData("FM.UI.SearchReference", "SearchIsFinished")]
    [InlineData("FM.UI.SearchResultReference", "RowData")]
    [InlineData("FM.UI.SearchResultReference", "LinkedRecord")]
    [InlineData("FM.UI.SearchResultReference", "Age")]
    [InlineData("FM.UI.PersonReference", "UniqueId")]
    [InlineData("FM.UI.PersonReference", "IsVirtual")]
    [InlineData("FM.UI.PersonReference", "Regenerated")]
    [InlineData("FM.UI.PersonReference", "IsPersonFemale")]
    [InlineData("FM.UI.PersonReference", "NationOfBirth")]
    [InlineData("FM.UI.PersonReference", "SecondNationalityReference")]
    [InlineData("FM.UI.PersonReference", "ContextJob")]
    [InlineData("FM.UI.PersonReference", "CareerStatsPerSeason")]
    [InlineData("FM.UI.PersonReference", "StaffHistory")]
    [InlineData("FM.UI.JobReference", "JobString")]
    [InlineData("FM.UI.NationReference", "Name")]
    [InlineData("FM.UI.CityReference", "Name")]
    [InlineData("FM.UI.ClubReference", "Name")]
    [InlineData("FM.UI.TeamReference", "Name")]
    [InlineData("FM.UI.CompReference", "Name")]
    public void RequiredMembers_IncludeThePropertiesTheReadsDependOn(string typeName, string member)
    {
        Assert.Contains(new RequiredMember(typeName, member), SelectionContract.RequiredMembers);
    }

    [Fact]
    public void EveryPropertyTheLiveReadsAskFor_IsOneTheCompatibilityGuardRequires()
    {
        var interop = RunEveryLiveRead();

        var asked = interop.Reads.SelectMany(batch => batch)
            .Concat(interop.Watches.SelectMany(watch => watch.Requests))
            .Select(request => new RequiredMember(request.Target.TypeName, request.Property))
            .Distinct()
            .ToArray();

        Assert.NotEmpty(asked);
        Assert.All(asked, member => Assert.Contains(member, SelectionContract.RequiredMembers));

        // And the other way round, but for the one property the contract names and no read takes.
        Assert.Equal(
            new[] { "FM.UI.SearchResultReference.Age" },
            SelectionContract.RequiredMembers.Except(asked).Select(member => member.ToString()));
    }

    [Fact]
    public void TheLiveReads_WriteOnlyTheSearchText_AndSendOnlyTheSearchReset()
    {
        var interop = RunEveryLiveRead();

        Assert.All(interop.Watches.SelectMany(watch => watch.Writes), write => Assert.Equal("Name", write.Property));
        Assert.All(interop.Watches, watch => Assert.Equal("FM.UI.SearchReference", watch.Target.TypeName));
        Assert.Equal(new[] { (SelectionContract.Search.ResetEvent, FakeCareer.Search) }, interop.Events);
        Assert.Empty(interop.CallsFromWatchCallbacks);
    }

    [Fact]
    public void SearchResetEvent_IsFmsOwnNumber()
    {
        Assert.Equal(1634760547u, SelectionContract.Search.ResetEvent);
    }

    [Fact]
    public void RecordKeys_AreFmsFourCharacterCodes()
    {
        Assert.Equal(FourCharacterCode.Of("110 "), SelectionContract.Record.KindKey);
        Assert.Equal(FourCharacterCode.Of("Guid"), SelectionContract.Record.SessionKey);
        Assert.Equal(FourCharacterCode.Of("dref"), SelectionContract.Record.DatabaseRecordKey);
        Assert.Equal(28, SelectionContract.Record.DatabaseRecordKind);
        Assert.Equal(1, SelectionContract.Record.PersonTable);
    }

    /// <summary>A search, a profile read and a manager read over a person who has every kind of detail and history.</summary>
    private static FakeGameInterop RunEveryLiveRead()
    {
        var career = new FakeCareer();
        var person = career.AddPerson(40, 9001, "Ada Okafor", "Okafor", career.Club(10, "Ashby Rovers"));
        career.AddEmptyProfile(person);
        career.Set(person, "Nation", InteropValue.FromReference(career.Nation(1, "Nigeria")));
        career.Set(person, "SecondNationalityReference", InteropValue.FromReference(career.Nation(2, "England")));
        career.Set(person, "CityOfBirth", InteropValue.FromReference(career.City(5, "Lagos")));
        career.Set(person, "ContextJob", InteropValue.FromReference(career.Job("Coach")));
        career.Set(person, "CareerStatsPerSeason", new InteropListValue(new InteropValue[]
        {
            FakeCareer.Row(
                ("SeasonYearLong", InteropValue.FromString("2009/10")),
                ("Team", InteropValue.FromReference(career.Team(100, "Ashby Rovers"))),
                ("Division", InteropValue.FromReference(career.Competition(200, "Northern League"))),
                ("Appearances", InteropValue.FromInteger(31)),
                ("Goals", InteropValue.FromInteger(7))),
        }));
        career.Set(person, "StaffHistory", new InteropListValue(new InteropValue[]
        {
            FakeCareer.Row(
                ("DateYearsRange", InteropValue.FromString("2019 - 2022")),
                ("Team", InteropValue.FromReference(career.Team(100, "Ashby Rovers"))),
                ("ContextJob", InteropValue.FromReference(career.Job("Coach")))),
        }));
        career.Set(FakeCareer.Game, "GameCurrentManager", InteropValue.FromReference(person));
        career.SearchFinds("ada", career.AddSearchResult(1, person, "Ada Okafor", "Coach", career.Nation(1, "Nigeria")));

        var directory = new PersonDirectory();
        var clock = new ManualClock();
        using (var search = new PersonSearchService(career.Interop, directory, clock.Read, clock.Advance))
        {
            Assert.Equal(9001, Assert.Single(search.Search("ada").Candidates).Uid);
        }

        Assert.NotNull(new PersonProfileReader(career.Interop, directory, new PersonaSourceCache()).ReadPerson(9001, 40).Value);
        Assert.Equal(CurrentManagerStatus.Read, new CurrentManagerReader(career.Interop, directory).Read().Status);
        return career.Interop;
    }
}
