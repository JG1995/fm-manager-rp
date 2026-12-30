using System;
using System.Linq;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class PersonCatalogReaderTests
{
    [Fact]
    public void Read_SyntheticCandidates_ReturnsLivePeopleAndUnreadableErrorCandidates()
    {
        var interop = SelectionFixtures.Load("search-candidates.json");

        var result = CreateReader(interop).Read();

        Assert.True(result.Succeeded);
        var candidates = result.Value!.Candidates;
        Assert.Equal(11, candidates.Count);
        Assert.Equal(new[] { 1001, 1002, 1003, 1004, 1005, 1006, 1007, 1008, 1009, 1010, 1011 }, candidates.Select(item => item.Uid));

        var activePlayer = candidates.Single(item => item.Uid == 1001);
        Assert.NotNull(activePlayer.Person);
        Assert.Null(activePlayer.ReadError);
        Assert.NotNull(activePlayer.Person!.Traits);
        Assert.Equal(new FmManagerRp.Core.People.PersonIdentity(1001, "Álex", "Sørensen", "Álex", 1), activePlayer.Person.Identity);

        var generated = candidates.Single(item => item.Uid == 1004);
        Assert.True(generated.Person!.Traits!.IsGenerated);

        var unreadableIdentity = candidates.Single(item => item.Uid == 1009);
        Assert.Null(unreadableIdentity.Person);
        Assert.Contains("Surname", unreadableIdentity.ReadError, StringComparison.Ordinal);

        var unreadableHistory = candidates.Single(item => item.Uid == 1010);
        Assert.Null(unreadableHistory.Person);
        Assert.Contains("CareerStatsPerSeason", unreadableHistory.ReadError, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_PersonMissingTraitMember_OnlyThatCandidateIsUnreadable()
    {
        var interop = SelectionFixtures.Load("search-candidates.json");
        interop.People[1001].Remove("IsVirtual");

        var result = CreateReader(interop).Read();

        Assert.True(result.Succeeded);
        var candidates = result.Value!.Candidates;
        var broken = candidates.Single(item => item.Uid == 1001);
        Assert.Null(broken.Person);
        Assert.Contains("IsVirtual", broken.ReadError, StringComparison.Ordinal);
        Assert.NotNull(candidates.Single(item => item.Uid == 1002).Person);
    }

    [Fact]
    public void Read_MissingLiveSearchResults_FailsClosed()
    {
        var interop = SelectionFixtures.Load("search-candidates.json");
        interop.SearchMembers.Remove("PersonList");

        var result = CreateReader(interop).Read();

        Assert.False(result.Succeeded);
        Assert.Contains("PersonList", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_UnsupportedContractVersion_FailsClosed()
    {
        var interop = SelectionFixtures.Load("search-candidates.json");
        var contract = SelectionContractCatalog.Current with { Version = 999 };

        var result = new PersonCatalogReader(interop, contract).Read();

        Assert.False(result.Succeeded);
        Assert.Contains("version", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    private static PersonCatalogReader CreateReader(SyntheticSelectionInterop interop) =>
        new(interop, SelectionContractCatalog.Current);
}
