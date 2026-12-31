using System;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Core.Creation;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class ManagerCreationReaderTests
{
    [Fact]
    public void ReadPersona_SyntheticFixture_ReturnsManagerIdentity()
    {
        var interop = SelectionFixtures.Load("manager-creation.json");

        var result = CreateReader(interop).ReadPersona();

        Assert.True(result.Succeeded);
        Assert.Equal(
            new ManagerPersonaSnapshot(
                501,
                "Álex",
                "Sørensen",
                Gender: 1,
                PastFootballCareer: 2,
                PastNonFootballCareerJobArea: 1,
                PastNonFootballCareerJobType: 3,
                PastNonFootballCareerJobRenown: 4,
                CoachingQualificationBadgeId: 5,
                Reputation: 600),
            result.Value);
        Assert.Null(result.Error);
    }

    [Fact]
    public void ReadPersona_MissingRequiredMember_FailsClosed()
    {
        var interop = SelectionFixtures.Load("manager-creation.json");
        interop.ManagerPersonaMembers.Remove("FirstName");

        var result = CreateReader(interop).ReadPersona();

        Assert.False(result.Succeeded);
        Assert.Contains("FirstName", result.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("FirstName")]
    [InlineData("SecondName")]
    public void ReadPersona_NullOrNonTextName_FailsClosed(string member)
    {
        var interop = SelectionFixtures.Load("manager-creation.json");
        interop.ManagerPersonaMembers[member] = InteropValue.Null;

        var result = CreateReader(interop).ReadPersona();

        Assert.False(result.Succeeded);
        Assert.Contains(member, result.Error, StringComparison.Ordinal);

        interop.ManagerPersonaMembers[member] = InteropValue.FromInteger(12);
        var wrongType = CreateReader(interop).ReadPersona();
        Assert.False(wrongType.Succeeded);
        Assert.Contains(member, wrongType.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadPersona_NonPositivePersonaUid_FailsClosed()
    {
        var interop = SelectionFixtures.Load("manager-creation.json");
        interop.ManagerPersonaMembers["UID"] = InteropValue.FromInteger(0);

        var result = CreateReader(interop).ReadPersona();

        Assert.False(result.Succeeded);
        Assert.Contains("UID", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadPersonaAndUid_UnsupportedContractVersion_FailsClosed()
    {
        var interop = SelectionFixtures.Load("manager-creation.json");
        var contract = SelectionContractCatalog.Current with { Version = 999 };
        var reader = new ManagerCreationReader(interop, contract);

        Assert.False(reader.ReadPersona().Succeeded);
        var uidRead = reader.ReadCreatedManagerUid();
        Assert.Equal(CreatedManagerUidReadStatus.Unreadable, uidRead.Status);
        Assert.Null(uidRead.Uid);
    }

    private static ManagerCreationReader CreateReader(SyntheticSelectionInterop interop) =>
        new(interop, SelectionContractCatalog.Current);
}
