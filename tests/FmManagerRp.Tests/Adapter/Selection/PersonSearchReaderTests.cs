using System;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class PersonSearchReaderTests
{
    [Fact]
    public void Read_SyntheticSearchFixture_ReturnsLivePersonUids()
    {
        var interop = SelectionFixtures.Load("search-results.json");
        var reader = CreateReader(interop);

        var result = reader.Read();

        Assert.True(result.Succeeded);
        Assert.Equal(new[] { 1001, 1002, 1003 }, result.Value!.Uids);
        Assert.Equal(3, result.Value.ReportedCount);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Read_EmptyResultList_ReturnsEmptyResults()
    {
        var interop = SelectionFixtures.Load("search-results.json");
        interop.SearchMembers["PersonList"] = new InteropListValue(Array.Empty<InteropValue>());
        interop.SearchMembers["PersonListCount"] = InteropValue.FromInteger(0);
        var reader = CreateReader(interop);

        var result = reader.Read();

        Assert.True(result.Succeeded);
        Assert.Empty(result.Value!.Uids);
        Assert.Equal(0, result.Value.ReportedCount);
    }

    [Fact]
    public void Read_MissingResultsMember_FailsClosed()
    {
        var interop = SelectionFixtures.Load("search-results.json");
        interop.SearchMembers.Remove("PersonList");

        var result = CreateReader(interop).Read();

        Assert.False(result.Succeeded);
        Assert.Contains("PersonList", result.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("PersonListCount")]
    public void Read_MissingCountMember_FailsClosed(string missingMember)
    {
        var interop = SelectionFixtures.Load("search-results.json");
        interop.SearchMembers.Remove(missingMember);

        var result = CreateReader(interop).Read();

        Assert.False(result.Succeeded);
        Assert.Contains(missingMember, result.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void Read_InvalidCount_FailsClosed(long count)
    {
        var interop = SelectionFixtures.Load("search-results.json");
        interop.SearchMembers["PersonListCount"] = InteropValue.FromInteger(count);

        var result = CreateReader(interop).Read();

        Assert.False(result.Succeeded);
        Assert.Contains("PersonListCount", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_NonIntegerCount_FailsClosed()
    {
        var interop = SelectionFixtures.Load("search-results.json");
        interop.SearchMembers["PersonListCount"] = InteropValue.FromString("3");

        var result = CreateReader(interop).Read();

        Assert.False(result.Succeeded);
        Assert.Contains("PersonListCount", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_ResultsNotList_FailsClosed()
    {
        var interop = SelectionFixtures.Load("search-results.json");
        interop.SearchMembers["PersonList"] = InteropValue.FromString("not a list");

        var result = CreateReader(interop).Read();

        Assert.False(result.Succeeded);
        Assert.Contains("not a list", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Read_NonReferenceItem_FailsClosed()
    {
        var interop = SelectionFixtures.Load("search-results.json");
        interop.SearchMembers["PersonList"] = new InteropListValue(new InteropValue[]
        {
            InteropValue.FromString("1001"),
        });

        var result = CreateReader(interop).Read();

        Assert.False(result.Succeeded);
        Assert.Contains("reference", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Read_NonPersonRecordKind_FailsClosed()
    {
        var interop = SelectionFixtures.Load("search-results.json");
        interop.SearchMembers["PersonList"] = new InteropListValue(new InteropValue[]
        {
            new InteropReferenceValue(24, 1001),
        });

        var result = CreateReader(interop).Read();

        Assert.False(result.Succeeded);
        Assert.Contains("record kind 24", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_NonPositiveUid_FailsClosed()
    {
        var interop = SelectionFixtures.Load("search-results.json");
        interop.SearchMembers["PersonList"] = new InteropListValue(new InteropValue[]
        {
            new InteropReferenceValue(1, 0),
        });

        var result = CreateReader(interop).Read();

        Assert.False(result.Succeeded);
        Assert.Contains("UID", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_DuplicateUids_AreDeduplicatedInOrder()
    {
        var interop = SelectionFixtures.Load("search-results.json");
        interop.SearchMembers["PersonList"] = new InteropListValue(new InteropValue[]
        {
            new InteropReferenceValue(1, 1002),
            new InteropReferenceValue(1, 1001),
            new InteropReferenceValue(1, 1002),
        });
        interop.SearchMembers["PersonListCount"] = InteropValue.FromInteger(3);

        var result = CreateReader(interop).Read();

        Assert.True(result.Succeeded);
        Assert.Equal(new[] { 1002, 1001 }, result.Value!.Uids);
    }

    [Fact]
    public void Read_UnsupportedContractVersion_FailsClosed()
    {
        var interop = SelectionFixtures.Load("search-results.json");
        var contract = SelectionContractCatalog.Current with { Version = 999 };
        var reader = new PersonSearchReader(interop, contract);

        var result = reader.Read();

        Assert.False(result.Succeeded);
        Assert.Contains("version", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    private static PersonSearchReader CreateReader(SyntheticSelectionInterop interop) =>
        new(interop, SelectionContractCatalog.Current);
}
