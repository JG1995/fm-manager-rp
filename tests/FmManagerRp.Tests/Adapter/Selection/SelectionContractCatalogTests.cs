using System;
using System.Linq;
using FmManagerRp.Adapter.Selection;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class SelectionContractCatalogTests
{
    [Fact]
    public void Resolve_CurrentBuildAndAllRequiredMembers_ReturnsVersionedContract()
    {
        var contract = SelectionContractCatalog.Current;
        var resolvedMembers = contract.Compatibility.RequiredInteropMembers.ToArray();

        var resolution = SelectionContractCatalog.Resolve(contract.GameBuild, resolvedMembers);

        Assert.True(resolution.IsSupported);
        Assert.NotNull(resolution.Contract);
        Assert.Equal(SelectionContractCatalog.CurrentVersion, resolution.Contract!.Version);
        Assert.Equal(SelectionContractCatalog.CurrentGameBuild, resolution.Contract.GameBuild);
        Assert.Empty(resolution.Reasons);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("27.1.0.0000000")]
    public void Resolve_UnknownOrMissingBuild_FailsClosed(string? gameBuild)
    {
        var resolvedMembers = SelectionContractCatalog.Current.Compatibility.RequiredInteropMembers.ToArray();

        var resolution = SelectionContractCatalog.Resolve(gameBuild, resolvedMembers);

        Assert.False(resolution.IsSupported);
        Assert.Null(resolution.Contract);
        Assert.Contains(resolution.Reasons, reason => reason.Contains("build", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Resolve_MissingRequiredMember_FailsClosedWithMemberReason()
    {
        var contract = SelectionContractCatalog.Current;
        var missing = contract.Compatibility.RequiredInteropMembers.First();
        var resolvedMembers = contract.Compatibility.RequiredInteropMembers
            .Where(member => !string.Equals(member, missing, StringComparison.Ordinal))
            .ToArray();

        var resolution = SelectionContractCatalog.Resolve(contract.GameBuild, resolvedMembers);

        Assert.False(resolution.IsSupported);
        Assert.Null(resolution.Contract);
        Assert.Contains(resolution.Reasons, reason => reason.Contains(missing, StringComparison.Ordinal));
    }

    [Fact]
    public void Resolve_NullResolvedMemberSet_FailsClosed()
    {
        var contract = SelectionContractCatalog.Current;

        var resolution = SelectionContractCatalog.Resolve(contract.GameBuild, null);

        Assert.False(resolution.IsSupported);
        Assert.NotEmpty(resolution.Reasons);
    }

    [Fact]
    public void Contract_IncludesPersonEligibilityMembers()
    {
        var contract = SelectionContractCatalog.Current;

        Assert.Equal("IsGenerated", contract.Layout.GeneratedMember);
        Assert.Equal("IsNewgen", contract.Layout.NewgenMember);
        Assert.Equal("IsHumanManaged", contract.Layout.HumanManagedMember);
        Assert.Equal("IsRetired", contract.Layout.RetiredMember);
        Assert.Contains("FM.UI.PersonReference.IsGenerated", contract.Compatibility.RequiredInteropMembers);
        Assert.Contains("FM.UI.PersonReference.IsNewgen", contract.Compatibility.RequiredInteropMembers);
        Assert.Contains("FM.UI.PersonReference.IsHumanManaged", contract.Compatibility.RequiredInteropMembers);
        Assert.Contains("FM.UI.PersonReference.IsRetired", contract.Compatibility.RequiredInteropMembers);
    }

    [Theory]
    [InlineData("PlayingHistory")]
    [InlineData("NonPlayingHistory")]
    public void Contract_RequiresPersonHistoryMembers(string memberName)
    {
        var contract = SelectionContractCatalog.Current;
        var member = "FM.UI.PersonReference." + memberName;

        Assert.Contains(member, contract.Compatibility.RequiredInteropMembers);

        var resolvedMembers = contract.Compatibility.RequiredInteropMembers
            .Where(resolved => !string.Equals(resolved, member, StringComparison.Ordinal))
            .ToArray();
        var resolution = SelectionContractCatalog.Resolve(contract.GameBuild, resolvedMembers);

        Assert.False(resolution.IsSupported);
        Assert.Null(resolution.Contract);
        Assert.Contains(resolution.Reasons, reason => reason.Contains(member, StringComparison.Ordinal));
    }

    [Fact]
    public void Contract_UsesCapturedRecordKindsAndReferenceIdentifiers()
    {
        var layout = SelectionContractCatalog.Current.Layout;

        Assert.Equal(1, layout.PersonRecordKind);
        Assert.Equal(73, layout.PersonSearchRecordId);
        Assert.Equal(28, layout.DatabaseRecordId);
        Assert.Equal(72, layout.PersonFilterRecordId);
        Assert.Equal("Hhum", layout.SearchManagerKey);
        Assert.Equal("Ttea", layout.SearchTeamKey);
        Assert.Equal("PersonList", layout.SearchResultsMember);
        Assert.Equal("PersonListCount", layout.SearchCountMember);
    }
}
