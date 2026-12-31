using System.Collections.Generic;
using System.Linq;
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

    private static readonly PlayingHistoryEntry NewSeason = new("2026/27", "Club A", "Fictional Premier", 0, 0);

    private static readonly NonPlayingHistoryEntry NewJob = new("2027 -", "Manager", "Club B");

    [Fact]
    public void KeepsIdentityAndHistoryOf_IdenticalRecords_ReturnsTrue()
    {
        Assert.True(PersonRecordComparer.KeepsIdentityAndHistoryOf(Record("Club A"), Record("Club A")));
    }

    [Fact]
    public void KeepsIdentityAndHistoryOf_ComparesHistoryRowsWhateverTheirListType()
    {
        var array = Record("Club A");
        var list = array with
        {
            History = new PersonHistory(
                new List<PlayingHistoryEntry>(array.History!.Playing),
                new List<NonPlayingHistoryEntry>(array.History.NonPlaying)),
        };

        Assert.True(PersonRecordComparer.KeepsIdentityAndHistoryOf(list, array));
        Assert.True(PersonRecordComparer.KeepsIdentityAndHistoryOf(array, list));
    }

    [Fact]
    public void KeepsIdentityAndHistoryOf_ChangedIdentity_ReturnsFalse()
    {
        var captured = Record("Club A");

        Assert.False(PersonRecordComparer.KeepsIdentityAndHistoryOf(
            captured with { Identity = captured.Identity with { Surname = "Changed" } },
            captured));
        Assert.False(PersonRecordComparer.KeepsIdentityAndHistoryOf(
            captured with { Identity = captured.Identity with { Name = "Jose Müller" } },
            captured));
        Assert.False(PersonRecordComparer.KeepsIdentityAndHistoryOf(
            captured with { Identity = captured.Identity with { Uid = 11 } },
            captured));
    }

    [Fact]
    public void KeepsIdentityAndHistoryOf_ChangedTraitsOrDetailsOnly_ReturnsTrue()
    {
        var captured = Record("Club A");
        var live = captured with
        {
            Traits = new PersonTraits(false, false, false, true),
            Details = Details with { Job = "Manager", Club = "Club B" },
        };

        Assert.True(PersonRecordComparer.KeepsIdentityAndHistoryOf(live, captured));
        Assert.True(PersonRecordComparer.KeepsIdentityAndHistoryOf(captured with { Traits = null, Details = null }, captured));
    }

    [Fact]
    public void KeepsIdentityAndHistoryOf_RowsFmAddedSinceTheCapture_AreItsOwn_AndLoseNothing()
    {
        // FM may add the current season's row to a player's statistics when the career starts.
        var captured = Record("Club A");
        var withNewSeason = captured with
        {
            History = captured.History! with { Playing = captured.History.Playing.Prepend(NewSeason).ToArray() },
        };
        var withNewJob = captured with
        {
            History = captured.History with { NonPlaying = captured.History.NonPlaying.Append(NewJob).ToArray() },
        };

        Assert.True(PersonRecordComparer.KeepsIdentityAndHistoryOf(withNewSeason, captured));
        Assert.True(PersonRecordComparer.KeepsIdentityAndHistoryOf(withNewJob, captured));
    }

    [Fact]
    public void KeepsIdentityAndHistoryOf_ACapturedRowThatIsMissingOrDifferent_ReturnsFalse()
    {
        var captured = Record("Club A");
        var changedPlaying = captured with
        {
            History = captured.History! with
            {
                Playing = new[] { new PlayingHistoryEntry("2025/26", "Club A", "Fictional Premier", 13, 3) },
            },
        };
        var changedNonPlaying = captured with
        {
            History = captured.History with
            {
                NonPlaying = new[] { new NonPlayingHistoryEntry("2026 -", "Scout", "Club A") },
            },
        };
        var lostPlaying = captured with
        {
            History = captured.History with { Playing = new[] { NewSeason } },
        };
        var lostNonPlaying = captured with
        {
            History = captured.History with { NonPlaying = System.Array.Empty<NonPlayingHistoryEntry>() },
        };

        Assert.False(PersonRecordComparer.KeepsIdentityAndHistoryOf(changedPlaying, captured));
        Assert.False(PersonRecordComparer.KeepsIdentityAndHistoryOf(changedNonPlaying, captured));
        Assert.False(PersonRecordComparer.KeepsIdentityAndHistoryOf(lostPlaying, captured));
        Assert.False(PersonRecordComparer.KeepsIdentityAndHistoryOf(lostNonPlaying, captured));
    }

    [Fact]
    public void KeepsIdentityAndHistoryOf_IsAboutWhatWasCaptured_NotAboutWhatIsLive()
    {
        var fewer = Record("Club A");
        var more = fewer with
        {
            History = fewer.History! with { Playing = fewer.History.Playing.Append(NewSeason).ToArray() },
        };

        Assert.True(PersonRecordComparer.KeepsIdentityAndHistoryOf(live: more, captured: fewer));
        Assert.False(PersonRecordComparer.KeepsIdentityAndHistoryOf(live: fewer, captured: more));
    }

    [Fact]
    public void KeepsIdentityAndHistoryOf_ARowCapturedTwice_MustStillBeThereTwice()
    {
        var row = new PlayingHistoryEntry("2025/26", "Club A", "Fictional Premier", 12, 3);
        var captured = Record("Club A") with
        {
            History = new PersonHistory(new[] { row, row }, System.Array.Empty<NonPlayingHistoryEntry>()),
        };
        var once = captured with { History = captured.History! with { Playing = new[] { row, NewSeason } } };
        var twice = captured with { History = captured.History with { Playing = new[] { NewSeason, row, row } } };

        Assert.False(PersonRecordComparer.KeepsIdentityAndHistoryOf(once, captured));
        Assert.True(PersonRecordComparer.KeepsIdentityAndHistoryOf(twice, captured));
    }

    [Fact]
    public void KeepsIdentityAndHistoryOf_RowsInAnotherOrder_AreTheSameRows()
    {
        var first = new PlayingHistoryEntry("2024/25", "Club A", "Fictional Premier", 30, 1);
        var second = new PlayingHistoryEntry("2025/26", "Club A", "Fictional Premier", 12, 3);
        var captured = Record("Club A") with
        {
            History = new PersonHistory(new[] { first, second }, System.Array.Empty<NonPlayingHistoryEntry>()),
        };
        var reordered = captured with { History = captured.History! with { Playing = new[] { second, first } } };

        Assert.True(PersonRecordComparer.KeepsIdentityAndHistoryOf(reordered, captured));
    }

    [Fact]
    public void KeepsIdentityAndHistoryOf_HistoryUnreadOnOneSide_ReturnsFalse_AndOnBothSidesTrue()
    {
        var captured = Record("Club A");
        var withoutHistory = captured with { History = null };

        Assert.False(PersonRecordComparer.KeepsIdentityAndHistoryOf(withoutHistory, captured));
        Assert.False(PersonRecordComparer.KeepsIdentityAndHistoryOf(captured, withoutHistory));
        Assert.True(PersonRecordComparer.KeepsIdentityAndHistoryOf(withoutHistory, captured with { History = null }));
    }

    [Fact]
    public void KeepsIdentityAndHistoryOf_NullRecord_ReturnsFalse()
    {
        var captured = Record("Club A");

        Assert.False(PersonRecordComparer.KeepsIdentityAndHistoryOf(captured, null));
        Assert.False(PersonRecordComparer.KeepsIdentityAndHistoryOf(null, captured));
        Assert.False(PersonRecordComparer.KeepsIdentityAndHistoryOf(null, null));
    }

    [Fact]
    public void RecordHint_IsNeverPartOfTheComparison()
    {
        var captured = Record("Club A") with { RecordHint = 4821 };
        var otherPersonAtSameHint = captured with { Identity = captured.Identity with { Uid = 11 } };

        Assert.True(PersonRecordComparer.KeepsIdentityAndHistoryOf(captured with { RecordHint = 99 }, captured));
        Assert.True(PersonRecordComparer.KeepsIdentityAndHistoryOf(captured with { RecordHint = null }, captured));
        Assert.False(PersonRecordComparer.KeepsIdentityAndHistoryOf(otherPersonAtSameHint, captured));
    }

    private static PersonRecord Record(string club) => new(
        Identity,
        new PersonHistory(
            new[] { new PlayingHistoryEntry("2025/26", club, "Fictional Premier", 12, 3) },
            new[] { new NonPlayingHistoryEntry("2026 -", "Coach", club) }),
        PersonTraits.Real,
        Details);
}
