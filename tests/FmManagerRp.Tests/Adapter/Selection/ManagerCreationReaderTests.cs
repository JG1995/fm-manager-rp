using System;
using FmManagerRp.Adapter.Selection;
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
        Assert.Equal(new ManagerPersonaSnapshot(501, "Álex", "Sørensen"), result.Value);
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
    public void ReadCreatedManagerUidIfPresent_Missing_ReturnsNull()
    {
        var interop = SelectionFixtures.Load("manager-creation.json");
        interop.ClearCreatedManagerUid();

        var result = CreateReader(interop).ReadCreatedManagerUidIfPresent();

        Assert.True(result.Succeeded);
        Assert.Null(result.Value);
        Assert.Null(result.Error);
    }

    [Fact]
    public void ReadCreatedManagerUidIfPresent_ReadFailure_FailsClosed()
    {
        var interop = SelectionFixtures.Load("manager-creation.json");
        interop.CreatedManagerUidReadShouldFail = true;
        interop.CreatedManagerUidReadFailure = "Created manager UID unreadable.";

        var result = CreateReader(interop).ReadCreatedManagerUidIfPresent();

        Assert.False(result.Succeeded);
        Assert.Null(result.Value);
        Assert.Equal("Created manager UID unreadable.", result.Error);
    }

    [Fact]
    public void ReadNewManagerUid_DistinctPositiveUid_Succeeds()
    {
        var interop = SelectionFixtures.Load("manager-creation.json");

        var result = CreateReader(interop).ReadNewManagerUid(1001);

        Assert.True(result.Succeeded);
        Assert.Equal(2001, result.Value);
    }

    [Fact]
    public void ReadNewManagerUid_EqualToOriginal_FailsClosed()
    {
        var interop = SelectionFixtures.Load("manager-creation.json");

        var result = CreateReader(interop).ReadNewManagerUid(2001);

        Assert.False(result.Succeeded);
        Assert.Contains("UID", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadNewManagerUid_Missing_FailsClosed()
    {
        var interop = SelectionFixtures.Load("manager-creation.json");
        interop.ClearCreatedManagerUid();

        var result = CreateReader(interop).ReadNewManagerUid(1001);

        Assert.False(result.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void ReadNewManagerUid_NonPositive_FailsClosed(int createdUid)
    {
        var interop = SelectionFixtures.Load("manager-creation.json");
        interop.SetCreatedManagerUid(createdUid);

        var result = CreateReader(interop).ReadNewManagerUid(1001);

        Assert.False(result.Succeeded);
        Assert.Contains("positive", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReadNewManagerUid_NonPositiveOriginal_FailsClosed()
    {
        var interop = SelectionFixtures.Load("manager-creation.json");

        var result = CreateReader(interop).ReadNewManagerUid(0);

        Assert.False(result.Succeeded);
        Assert.Contains("original", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReadPersonaAndUid_UnsupportedContractVersion_FailsClosed()
    {
        var interop = SelectionFixtures.Load("manager-creation.json");
        var contract = SelectionContractCatalog.Current with { Version = 999 };
        var reader = new ManagerCreationReader(interop, contract);

        Assert.False(reader.ReadPersona().Succeeded);
        Assert.False(reader.ReadNewManagerUid(1001).Succeeded);
    }

    private static ManagerCreationReader CreateReader(SyntheticSelectionInterop interop) =>
        new(interop, SelectionContractCatalog.Current);
}
