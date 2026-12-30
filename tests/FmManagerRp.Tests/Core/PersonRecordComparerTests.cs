using FmManagerRp.Core.People;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class PersonRecordComparerTests
{
    private static readonly PersonIdentity Identity = new(10, "José", "Müller", "若");

    [Fact]
    public void AreEquivalent_IdenticalRecords_ReturnsTrue()
    {
        var first = Record("Club A");
        var second = Record("Club A");

        Assert.True(PersonRecordComparer.AreEquivalent(first, second));
    }

    [Fact]
    public void AreEquivalent_ChangedIdentity_ReturnsFalse()
    {
        var first = Record("Club A");
        var second = first with { Identity = first.Identity with { SecondName = "Changed" } };

        Assert.False(PersonRecordComparer.AreEquivalent(first, second));
    }

    [Fact]
    public void AreEquivalent_ChangedHistoryEntry_ReturnsFalse()
    {
        var first = Record("Club A");
        var second = Record("Club B");

        Assert.False(PersonRecordComparer.AreEquivalent(first, second));
    }

    [Fact]
    public void AreEquivalent_MissingHistory_ReturnsFalse()
    {
        var first = Record("Club A");

        Assert.False(PersonRecordComparer.AreEquivalent(first, first with { History = null }));
    }

    [Fact]
    public void AreEquivalent_ChangedTraits_ReturnsFalse()
    {
        var first = Record("Club A") with { Traits = PersonTraits.Real };
        var second = first with { Traits = new PersonTraits(false, false, false, true) };

        Assert.False(PersonRecordComparer.AreEquivalent(first, second));
    }

    [Fact]
    public void AreSameIdentityAndHistory_ChangedTraitsOnly_ReturnsTrue()
    {
        var first = Record("Club A") with { Traits = PersonTraits.Real };
        var second = first with { Traits = new PersonTraits(false, false, false, true) };

        Assert.True(PersonRecordComparer.AreSameIdentityAndHistory(first, second));
    }

    [Fact]
    public void AreSameIdentityAndHistory_ChangedIdentityOrHistory_ReturnsFalse()
    {
        var first = Record("Club A");
        var changedIdentity = first with { Identity = first.Identity with { SecondName = "Changed" } };
        var changedHistory = Record("Club B");

        Assert.False(PersonRecordComparer.AreSameIdentityAndHistory(first, changedIdentity));
        Assert.False(PersonRecordComparer.AreSameIdentityAndHistory(first, changedHistory));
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
            new[] { new PlayingHistoryEntry(2025, club, "Fictional Premier", 12, 3) },
            new[] { new NonPlayingHistoryEntry(2026, "Coach", club) }));
}
