using System;
using System.Collections.Generic;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Core.People;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class PersonProfileReaderTests
{
    [Fact]
    public void Read_ActivePlayerFixture_ReturnsIdentityAndCompleteHistory()
    {
        var interop = SelectionFixtures.Load("person-active-player.json");

        var result = CreateReader(interop).Read(1001);

        Assert.True(result.Succeeded);
        var person = result.Value!;
        Assert.Equal(new PersonIdentity(1001, "Álex", "Sørensen", "Álex"), person.Identity);
        var history = person.History!;
        Assert.Equal(
            new[]
            {
                new PlayingHistoryEntry(2025, "Synthetic Athletic", "Fictional Premier", 21, 4),
                new PlayingHistoryEntry(2024, "FC Fiktiv", "Fictional First", 14, 1),
            },
            history.Playing);
        Assert.Empty(history.NonPlaying);
    }

    [Fact]
    public void Read_EmptyHistoryFixture_ReturnsValidEmptyHistory()
    {
        var interop = SelectionFixtures.Load("person-empty-history.json");

        var result = CreateReader(interop).Read(1002);

        Assert.True(result.Succeeded);
        Assert.Equal(new PersonIdentity(1002, "Mia", "O'Neil", "Mia"), result.Value!.Identity);
        Assert.NotNull(result.Value.History);
        Assert.Empty(result.Value.History!.Playing);
        Assert.Empty(result.Value.History.NonPlaying);
    }

    [Fact]
    public void Read_StaffFixture_PreservesUnicodeAndNonPlayingHistory()
    {
        var interop = SelectionFixtures.Load("person-active-staff.json");

        var result = CreateReader(interop).Read(1003);

        Assert.True(result.Succeeded);
        Assert.Equal(new PersonIdentity(1003, "若林", "蓮", string.Empty), result.Value!.Identity);
        Assert.Empty(result.Value.History!.Playing);
        Assert.Equal(
            new[] { new NonPlayingHistoryEntry(2025, "Head of Youth", "Synthetic Athletic") },
            result.Value.History.NonPlaying);
    }

    [Fact]
    public void Read_RealPersonFixture_ReturnsRealTraits()
    {
        var interop = SelectionFixtures.Load("person-active-player.json");

        var result = CreateReader(interop).Read(1001);

        Assert.True(result.Succeeded);
        Assert.Equal(PersonTraits.Real, result.Value!.Traits);
    }

    [Fact]
    public void Read_RetiredTrait_IsPreserved()
    {
        var interop = SelectionFixtures.Load("person-active-player.json");
        interop.People[1001]["IsRetired"] = InteropValue.FromBoolean(true);

        var result = CreateReader(interop).Read(1001);

        Assert.True(result.Succeeded);
        Assert.True(result.Value!.Traits!.IsRetired);
    }

    [Theory]
    [InlineData("IsGenerated")]
    [InlineData("IsNewgen")]
    [InlineData("IsHumanManaged")]
    [InlineData("IsRetired")]
    public void Read_MissingTraitMember_FailsClosed(string member)
    {
        var interop = SelectionFixtures.Load("person-active-player.json");
        interop.People[1001].Remove(member);

        var result = CreateReader(interop).Read(1001);

        Assert.False(result.Succeeded);
        Assert.Contains(member, result.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("IsGenerated")]
    [InlineData("IsNewgen")]
    [InlineData("IsHumanManaged")]
    [InlineData("IsRetired")]
    public void Read_NullOrNonBooleanTraitMember_FailsClosed(string member)
    {
        var interop = SelectionFixtures.Load("person-active-player.json");
        interop.People[1001][member] = InteropValue.Null;

        var nullResult = CreateReader(interop).Read(1001);
        Assert.False(nullResult.Succeeded);
        Assert.Contains(member, nullResult.Error, StringComparison.Ordinal);

        interop.People[1001][member] = InteropValue.FromInteger(1);
        var wrongTypeResult = CreateReader(interop).Read(1001);
        Assert.False(wrongTypeResult.Succeeded);
        Assert.Contains(member, wrongTypeResult.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_MissingPlayingHistoryMember_FailsClosedRatherThanEmpty()
    {
        var interop = SelectionFixtures.Load("person-active-player.json");
        interop.People[1001].Remove("PlayingHistory");

        var result = CreateReader(interop).Read(1001);

        Assert.False(result.Succeeded);
        Assert.Contains("PlayingHistory", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_MissingNonPlayingHistoryMember_FailsClosedRatherThanEmpty()
    {
        var interop = SelectionFixtures.Load("person-active-player.json");
        interop.People[1001].Remove("NonPlayingHistory");

        var result = CreateReader(interop).Read(1001);

        Assert.False(result.Succeeded);
        Assert.Contains("NonPlayingHistory", result.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("PlayingHistory")]
    [InlineData("NonPlayingHistory")]
    public void Read_HistoryNotList_FailsClosed(string member)
    {
        var interop = SelectionFixtures.Load("person-active-player.json");
        interop.People[1001][member] = InteropValue.FromString("invalid");

        var result = CreateReader(interop).Read(1001);

        Assert.False(result.Succeeded);
        Assert.Contains(member, result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_HistoryEntryMissingMember_FailsClosed()
    {
        var interop = SelectionFixtures.Load("person-active-player.json");
        var list = (InteropListValue)interop.People[1001]["PlayingHistory"];
        var entry = (InteropRecordValue)list.Items[0];
        var members = new Dictionary<string, InteropValue>(entry.Members, StringComparer.Ordinal);
        members.Remove("Goals");
        interop.People[1001]["PlayingHistory"] = new InteropListValue(new InteropValue[]
        {
            new InteropRecordValue(members),
        });

        var result = CreateReader(interop).Read(1001);

        Assert.False(result.Succeeded);
        Assert.Contains("Goals", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_HistoryEntryWrongValueType_FailsClosed()
    {
        var interop = SelectionFixtures.Load("person-active-player.json");
        var entry = (InteropRecordValue)((InteropListValue)interop.People[1001]["PlayingHistory"]).Items[0];
        var members = new Dictionary<string, InteropValue>(entry.Members, StringComparer.Ordinal)
        {
            ["Appearances"] = InteropValue.FromString("21"),
        };
        interop.People[1001]["PlayingHistory"] = new InteropListValue(new InteropValue[]
        {
            new InteropRecordValue(members),
        });

        var result = CreateReader(interop).Read(1001);

        Assert.False(result.Succeeded);
        Assert.Contains("Appearances", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_HistoryEntryNegativeStatistic_FailsClosed()
    {
        var interop = SelectionFixtures.Load("person-active-player.json");
        var entry = (InteropRecordValue)((InteropListValue)interop.People[1001]["PlayingHistory"]).Items[0];
        var members = new Dictionary<string, InteropValue>(entry.Members, StringComparer.Ordinal)
        {
            ["Goals"] = InteropValue.FromInteger(-1),
        };
        interop.People[1001]["PlayingHistory"] = new InteropListValue(new InteropValue[]
        {
            new InteropRecordValue(members),
        });

        var result = CreateReader(interop).Read(1001);

        Assert.False(result.Succeeded);
        Assert.Contains("Goals", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_HistoryEntryNotRecord_FailsClosed()
    {
        var interop = SelectionFixtures.Load("person-active-player.json");
        interop.People[1001]["PlayingHistory"] = new InteropListValue(new InteropValue[]
        {
            InteropValue.FromString("2025"),
        });

        var result = CreateReader(interop).Read(1001);

        Assert.False(result.Succeeded);
        Assert.Contains("playing history", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Read_UidMismatch_FailsClosed()
    {
        var interop = SelectionFixtures.Load("person-active-player.json");
        interop.People[1001]["UID"] = InteropValue.FromInteger(9999);

        var result = CreateReader(interop).Read(1001);

        Assert.False(result.Succeeded);
        Assert.Contains("9999", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_MissingIdentityMember_FailsClosed()
    {
        var interop = SelectionFixtures.Load("person-active-player.json");
        interop.People[1001].Remove("FirstName");

        var result = CreateReader(interop).Read(1001);

        Assert.False(result.Succeeded);
        Assert.Contains("FirstName", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_NullRequiredIdentityMember_FailsClosed()
    {
        var interop = SelectionFixtures.Load("person-active-player.json");
        interop.People[1001]["SecondName"] = InteropValue.Null;

        var result = CreateReader(interop).Read(1001);

        Assert.False(result.Succeeded);
        Assert.Contains("SecondName", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_WrongIdentityMemberType_FailsClosed()
    {
        var interop = SelectionFixtures.Load("person-active-player.json");
        interop.People[1001]["FirstName"] = InteropValue.FromInteger(42);

        var result = CreateReader(interop).Read(1001);

        Assert.False(result.Succeeded);
        Assert.Contains("FirstName", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_AbsentLivePerson_FailsClosed()
    {
        var interop = SelectionFixtures.Load("person-active-player.json");

        var result = CreateReader(interop).Read(4040);

        Assert.False(result.Succeeded);
        Assert.Contains("4040", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_NonPositiveUid_FailsClosed()
    {
        var interop = SelectionFixtures.Load("person-active-player.json");

        var result = CreateReader(interop).Read(0);

        Assert.False(result.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public void Read_UnsupportedContractVersion_FailsClosed()
    {
        var interop = SelectionFixtures.Load("person-active-player.json");
        var contract = SelectionContractCatalog.Current with { Version = 999 };
        var reader = new PersonProfileReader(interop, contract);

        var result = reader.Read(1001);

        Assert.False(result.Succeeded);
        Assert.Contains("version", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    private static PersonProfileReader CreateReader(SyntheticSelectionInterop interop) =>
        new(interop, SelectionContractCatalog.Current);
}
