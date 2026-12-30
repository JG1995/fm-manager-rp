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

        Assert.Equal("IsVirtual", contract.Layout.GeneratedMember);
        Assert.Equal("Regenerated", contract.Layout.NewgenMember);
        Assert.Equal("IsHuman", contract.Layout.HumanManagedMember);
        Assert.Equal("IsRetired", contract.Layout.RetiredMember);
        Assert.Contains("FM.UI.PersonReference.IsVirtual", contract.Compatibility.RequiredInteropMembers);
        Assert.Contains("FM.UI.PersonReference.Regenerated", contract.Compatibility.RequiredInteropMembers);
        Assert.Contains("FM.UI.PersonReference.IsHuman", contract.Compatibility.RequiredInteropMembers);
        Assert.Contains("FM.UI.PersonReference.IsRetired", contract.Compatibility.RequiredInteropMembers);
    }

    [Theory]
    [InlineData("CareerStatsPerSeason")]
    [InlineData("JobHistory")]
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
    public void Contract_UsesRealFm27PersonAndPersonaMemberNames()
    {
        var contract = SelectionContractCatalog.Current;
        var layout = contract.Layout;

        Assert.Equal("27.2.1+2536568", SelectionContractCatalog.CurrentGameBuild);
        Assert.Equal("Name", layout.PersonNameMember);
        Assert.Equal("Surname", layout.PersonSurnameMember);
        Assert.Equal("InitialSurname", layout.PersonInitialSurnameMember);
        Assert.Equal("HasCommonName", layout.PersonHasCommonNameMember);
        Assert.Equal("HasNickname", layout.PersonHasNicknameMember);
        Assert.Equal("Gender", layout.PersonGenderMember);
        Assert.Equal("CareerStatsPerSeason", layout.PersonPlayingHistoryMember);
        Assert.Equal("JobHistory", layout.PersonNonPlayingHistoryMember);
        Assert.Equal("FirstName", layout.ManagerFirstNameMember);
        Assert.Equal("SecondName", layout.ManagerSecondNameMember);
        Assert.Equal("Gender", layout.ManagerGenderMember);
        Assert.Equal("PastFootballCareer", layout.ManagerPastFootballCareerMember);
        Assert.Equal("PastNonFootballCareerJobArea", layout.ManagerPastNonFootballCareerJobAreaMember);
        Assert.Equal("PastNonFootballCareerJobType", layout.ManagerPastNonFootballCareerJobTypeMember);
        Assert.Equal("PastNonFootballCareerJobRenown", layout.ManagerPastNonFootballCareerJobRenownMember);
        Assert.Equal("CoachingQualificationBadgeID", layout.ManagerCoachingQualificationBadgeIdMember);
        Assert.Equal("Reputation", layout.ManagerReputationMember);
        Assert.Contains("FM.UI.PersonReference.CareerStatsPerSeason", contract.Compatibility.RequiredInteropMembers);
        Assert.Contains("FM.UI.PersonReference.JobHistory", contract.Compatibility.RequiredInteropMembers);
        Assert.Contains("FM.UI.ManagerPersonaReference.PastFootballCareer", contract.Compatibility.RequiredInteropMembers);
        Assert.Contains("FM.UI.ManagerPersonaReference.PastNonFootballCareerJobArea", contract.Compatibility.RequiredInteropMembers);
        Assert.Contains("FM.UI.ManagerPersonaReference.PastNonFootballCareerJobType", contract.Compatibility.RequiredInteropMembers);
        Assert.Contains("FM.UI.ManagerPersonaReference.PastNonFootballCareerJobRenown", contract.Compatibility.RequiredInteropMembers);
        Assert.Contains("FM.UI.ManagerPersonaReference.Gender", contract.Compatibility.RequiredInteropMembers);
        Assert.Equal("year", layout.PlayingHistoryLayout.YearMember);
        Assert.Equal("team", layout.PlayingHistoryLayout.ClubMember);
        Assert.Equal("division", layout.PlayingHistoryLayout.DivisionMember);
        Assert.Equal("total-apps", layout.PlayingHistoryLayout.AppearancesMember);
        Assert.Equal("goals", layout.PlayingHistoryLayout.GoalsMember);
        Assert.Equal("year", layout.NonPlayingHistoryLayout.YearMember);
        Assert.Equal("position", layout.NonPlayingHistoryLayout.RoleMember);
        Assert.Equal("team", layout.NonPlayingHistoryLayout.ClubMember);
        Assert.Contains("FM.UI.CareerStatsReference", contract.Compatibility.RequiredInteropMembers);
        Assert.Contains("FM.UI.JobHistoryReference", contract.Compatibility.RequiredInteropMembers);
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
