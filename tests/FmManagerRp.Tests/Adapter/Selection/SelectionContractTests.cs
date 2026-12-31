using System;
using System.Linq;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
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
}
