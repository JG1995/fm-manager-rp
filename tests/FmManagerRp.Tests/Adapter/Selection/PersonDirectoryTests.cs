using System;
using System.Linq;
using System.Threading.Tasks;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class PersonDirectoryTests
{
    private static readonly uint Kind = FourCharacterCode.Of("110 ");
    private static readonly uint Session = FourCharacterCode.Of("Guid");
    private static readonly uint DatabaseRecord = FourCharacterCode.Of("dref");

    private static readonly FmReference Game = FmReference.Create("FM.UI.GameReference", (Kind, 54), (Session, 7001));

    [Fact]
    public void ForRecordHint_BuildsAPersonReferenceInTheGamesSession()
    {
        var person = PersonDirectory.ForRecordHint(Game, 1234);

        Assert.Equal("FM.UI.PersonReference", person.TypeName);
        Assert.Equal(
            new[]
            {
                new FmReferencePair(Kind, 28),
                new FmReferencePair(Session, 7001),
                new FmReferencePair(DatabaseRecord, (1 << 24) | 1234),
            },
            person.Pairs);
    }

    [Fact]
    public void ForRecordHint_GameWithoutASession_LeavesTheSessionOut()
    {
        var person = PersonDirectory.ForRecordHint(FmReference.Create("FM.UI.GameReference", (Kind, 54)), 5);

        Assert.Equal(new[] { Kind, DatabaseRecord }, person.Pairs.Select(pair => pair.Key));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(509_584)]
    [InlineData(0x00FF_FFFF)]
    public void RecordHint_OfAReferenceBuiltFromAHint_IsThatHint(int hint)
    {
        var person = PersonDirectory.ForRecordHint(Game, hint);

        Assert.True(PersonDirectory.TryGetRecordHint(person, out var read));
        Assert.Equal(hint, read);
        Assert.True(new InteropReferenceValue(person).TryGetDatabaseRecord(out var table, out var index));
        Assert.Equal(1, table);
        Assert.Equal(hint, index);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0x0100_0000)]
    [InlineData(int.MaxValue)]
    public void ForRecordHint_IndexThatDoesNotFitTheRecordPair_IsRefused(int hint)
    {
        Assert.False(PersonDirectory.IsRecordHint(hint));
        Assert.Throws<ArgumentOutOfRangeException>(() => PersonDirectory.ForRecordHint(Game, hint));
    }

    [Fact]
    public void TryGetRecordHint_ReferenceThatIsNoPersonRecord_IsNotAPerson()
    {
        var club = FmReference.Create("FM.UI.ClubReference", (Kind, 28), (DatabaseRecord, (3 << 24) | 77));
        var search = FmReference.Create("FM.UI.SearchReference", (Kind, 98));

        Assert.False(PersonDirectory.TryGetRecordHint(club, out _));
        Assert.False(PersonDirectory.TryGetRecordHint(search, out _));
    }

    [Fact]
    public void TryGetPerson_FmsOwnPersonReference_IsTakenAsItIs()
    {
        // The pairs stay as FM ordered them, with whatever else FM attached.
        var handedOut = FmReference.Create(
            "FM.UI.PersonReference",
            (DatabaseRecord, (1 << 24) | 40),
            (Session, 7001),
            (Kind, 28),
            (FourCharacterCode.Of("xtra"), 9));

        Assert.True(PersonDirectory.TryGetPerson(Game, handedOut, out var person, out var hint));
        Assert.Same(handedOut, person);
        Assert.Equal(40, hint);
    }

    [Fact]
    public void TryGetPerson_AnotherClassThatAddressesAPersonRecord_BecomesThatRecordsPersonReference()
    {
        var searchResult = FmReference.Create("FM.UI.SearchResultReference", (Kind, 99), (DatabaseRecord, (1 << 24) | 40));

        Assert.True(PersonDirectory.TryGetPerson(Game, searchResult, out var person, out var hint));
        Assert.Equal(PersonDirectory.ForRecordHint(Game, 40), person);
        Assert.Equal(40, hint);
    }

    [Fact]
    public void TryGetPerson_ReferenceThatAddressesNoPersonRecord_IsNoPerson()
    {
        var club = FmReference.Create("FM.UI.ClubReference", (Kind, 28), (DatabaseRecord, (3 << 24) | 77));
        var bare = FmReference.Create("FM.UI.PersonReference", (Kind, 28), (Session, 7001));

        Assert.False(PersonDirectory.TryGetPerson(Game, club, out _, out _));
        Assert.False(PersonDirectory.TryGetPerson(Game, bare, out _, out _));
    }

    [Fact]
    public void Remember_KeepsWhereAUniqueIdWasLastSeen()
    {
        var directory = new PersonDirectory();
        var first = PersonDirectory.ForRecordHint(Game, 10);
        var moved = PersonDirectory.ForRecordHint(Game, 11);

        Assert.False(directory.TryGet(500, out _));

        directory.Remember(500, first);
        directory.Remember(501, PersonDirectory.ForRecordHint(Game, 12));
        directory.Remember(500, moved);

        Assert.True(directory.TryGet(500, out var found));
        Assert.Equal(moved, found);
    }

    [Fact]
    public void Forget_DropsOneEntry_AndClearDropsAll()
    {
        var directory = new PersonDirectory();
        directory.Remember(500, PersonDirectory.ForRecordHint(Game, 10));
        directory.Remember(501, PersonDirectory.ForRecordHint(Game, 11));

        directory.Forget(500);
        Assert.False(directory.TryGet(500, out _));
        Assert.True(directory.TryGet(501, out _));

        directory.Clear();
        Assert.False(directory.TryGet(501, out _));
    }

    [Fact]
    public void Directory_IsSafeToUseFromSeveralThreads()
    {
        var directory = new PersonDirectory();

        Parallel.For(0, 2_000, index =>
        {
            directory.Remember(index % 50, PersonDirectory.ForRecordHint(Game, index));
            directory.TryGet((index + 7) % 50, out _);
            if (index % 97 == 0)
            {
                directory.Forget(index % 50);
            }
        });

        directory.Remember(7, PersonDirectory.ForRecordHint(Game, 7));
        Assert.True(directory.TryGet(7, out var person));
        Assert.Equal(PersonDirectory.ForRecordHint(Game, 7), person);
    }
}
