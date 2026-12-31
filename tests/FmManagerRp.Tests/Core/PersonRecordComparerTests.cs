using System.Collections.Generic;
using FmManagerRp.Core.People;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class PersonRecordComparerTests
{
    private static readonly PersonIdentity Identity = new(10, "José Müller", "Müller");

    private static readonly PersonDetails Details = new(
        DateOfBirth: "12/3/1990",
        Nationality: "Österreich",
        CityOfBirth: "Kraków",
        IsFemale: false,
        Job: "Coach",
        Club: "Fútbol Ñandú");

    [Fact]
    public void AreEquivalent_IdenticalRecords_ReturnsTrue()
    {
        Assert.True(PersonRecordComparer.AreEquivalent(Record("Club A"), Record("Club A")));
    }

    [Fact]
    public void AreEquivalent_ComparesHistoryListsElementWiseWhateverTheirListType()
    {
        var array = Record("Club A");
        var list = array with
        {
            History = new PersonHistory(
                new List<PlayingHistoryEntry>(array.History!.Playing),
                new List<NonPlayingHistoryEntry>(array.History.NonPlaying)),
        };

        Assert.True(PersonRecordComparer.AreEquivalent(array, list));
    }

    [Fact]
    public void AreEquivalent_ChangedIdentity_ReturnsFalse()
    {
        var first = Record("Club A");

        Assert.False(PersonRecordComparer.AreEquivalent(
            first,
            first with { Identity = first.Identity with { Surname = "Changed" } }));
        Assert.False(PersonRecordComparer.AreEquivalent(
            first,
            first with { Identity = first.Identity with { Name = "Jose Müller" } }));
        Assert.False(PersonRecordComparer.AreEquivalent(
            first,
            first with { Identity = first.Identity with { Uid = 11 } }));
    }

    [Fact]
    public void AreEquivalent_ChangedPlayingOrNonPlayingEntry_ReturnsFalse()
    {
        var first = Record("Club A");
        var changedPlaying = first with
        {
            History = first.History! with
            {
                Playing = new[] { new PlayingHistoryEntry("2025/26", "Club A", "Fictional Premier", 13, 3) },
            },
        };
        var changedNonPlaying = first with
        {
            History = first.History with
            {
                NonPlaying = new[] { new NonPlayingHistoryEntry("2026 -", "Scout", "Club A") },
            },
        };
        var extraEntry = first with
        {
            History = first.History with
            {
                NonPlaying = new[]
                {
                    first.History.NonPlaying[0],
                    new NonPlayingHistoryEntry("2027 -", "Manager", "Club B"),
                },
            },
        };

        Assert.False(PersonRecordComparer.AreEquivalent(first, changedPlaying));
        Assert.False(PersonRecordComparer.AreEquivalent(first, changedNonPlaying));
        Assert.False(PersonRecordComparer.AreEquivalent(first, extraEntry));
    }

    [Fact]
    public void AreEquivalent_HistoryMissingOnOneSide_ReturnsFalseAndOnBothSidesTrue()
    {
        var first = Record("Club A");
        var withoutHistory = first with { History = null };

        Assert.False(PersonRecordComparer.AreEquivalent(first, withoutHistory));
        Assert.False(PersonRecordComparer.AreEquivalent(withoutHistory, first));
        Assert.True(PersonRecordComparer.AreEquivalent(withoutHistory, first with { History = null }));
    }

    [Fact]
    public void AreEquivalent_ChangedTraits_ReturnsFalse()
    {
        var first = Record("Club A");
        var second = first with { Traits = new PersonTraits(false, false, false, true) };

        Assert.False(PersonRecordComparer.AreEquivalent(first, second));
        Assert.False(PersonRecordComparer.AreEquivalent(first, first with { Traits = null }));
    }

    [Fact]
    public void AreEquivalent_ChangedDetails_ReturnsFalse()
    {
        var first = Record("Club A");

        Assert.False(PersonRecordComparer.AreEquivalent(first, first with { Details = Details with { Club = "Club B" } }));
        Assert.False(PersonRecordComparer.AreEquivalent(first, first with { Details = null }));
        Assert.True(PersonRecordComparer.AreEquivalent(first, first with { Details = Details with { } }));
    }

    [Fact]
    public void AreEquivalent_NullRecords_AreEquivalentOnlyToEachOther()
    {
        var first = Record("Club A");

        Assert.True(PersonRecordComparer.AreEquivalent(null, null));
        Assert.False(PersonRecordComparer.AreEquivalent(first, null));
        Assert.False(PersonRecordComparer.AreEquivalent(null, first));
    }

    [Fact]
    public void RecordHint_IsNeverPartOfTheComparison()
    {
        var first = Record("Club A") with { RecordHint = 4821 };
        var movedRecord = first with { RecordHint = 99 };
        var otherPersonAtSameHint = first with { Identity = first.Identity with { Uid = 11 } };

        Assert.True(PersonRecordComparer.AreEquivalent(first, movedRecord));
        Assert.True(PersonRecordComparer.AreEquivalent(first, first with { RecordHint = null }));
        Assert.True(PersonRecordComparer.AreSameIdentityAndHistory(first, movedRecord));
        Assert.False(PersonRecordComparer.AreEquivalent(first, otherPersonAtSameHint));
        Assert.False(PersonRecordComparer.AreSameIdentityAndHistory(first, otherPersonAtSameHint));
    }

    [Fact]
    public void AreSameIdentityAndHistory_ChangedTraitsOrDetailsOnly_ReturnsTrue()
    {
        var first = Record("Club A");
        var second = first with
        {
            Traits = new PersonTraits(false, false, false, true),
            Details = Details with { Job = "Manager", Club = "Club B" },
        };

        Assert.True(PersonRecordComparer.AreSameIdentityAndHistory(first, second));
        Assert.True(PersonRecordComparer.AreSameIdentityAndHistory(first, first with { Traits = null, Details = null }));
    }

    [Fact]
    public void AreSameIdentityAndHistory_ChangedIdentityOrHistory_ReturnsFalse()
    {
        var first = Record("Club A");
        var changedIdentity = first with { Identity = first.Identity with { Surname = "Changed" } };
        var changedHistory = Record("Club B");

        Assert.False(PersonRecordComparer.AreSameIdentityAndHistory(first, changedIdentity));
        Assert.False(PersonRecordComparer.AreSameIdentityAndHistory(first, changedHistory));
        Assert.False(PersonRecordComparer.AreSameIdentityAndHistory(first, first with { History = null }));
    }

    [Fact]
    public void AreSameIdentityAndHistory_NullRecord_ReturnsFalse()
    {
        var first = Record("Club A");

        Assert.False(PersonRecordComparer.AreSameIdentityAndHistory(first, null));
        Assert.False(PersonRecordComparer.AreSameIdentityAndHistory(null, first));
        Assert.False(PersonRecordComparer.AreSameIdentityAndHistory(null, null));
    }

    private static PersonRecord Record(string club) => new(
        Identity,
        new PersonHistory(
            new[] { new PlayingHistoryEntry("2025/26", club, "Fictional Premier", 12, 3) },
            new[] { new NonPlayingHistoryEntry("2026 -", "Coach", club) }),
        PersonTraits.Real,
        Details);
}
