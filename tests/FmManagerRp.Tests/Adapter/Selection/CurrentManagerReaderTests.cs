using System;
using System.Linq;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.People;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class CurrentManagerReaderTests
{
    private readonly FakeCareer _career = new();
    private readonly PersonDirectory _directory = new();

    private FakeGameInterop Interop => _career.Interop;

    [Fact]
    public void Read_WithoutAGame_IsNoGame_AndAsksNothing()
    {
        Interop.Game = GameRead.NoGame();

        var read = NewReader().Read();

        Assert.Equal(CurrentManagerRead.NoGame(), read);
        Assert.Empty(Interop.Reads);
    }

    [Fact]
    public void Read_WhenTheGameCouldNotBeRead_IsUnreadable_NotNoGame()
    {
        // "No game" abandons a pending operation; a read that merely failed must not.
        Interop.Game = GameRead.Failed("FM's running game could not be read: timed out");

        var read = NewReader().Read();

        Assert.Equal(CurrentManagerStatus.Unreadable, read.Status);
        Assert.Equal("FM's running game could not be read: timed out", read.Error);
        Assert.Empty(Interop.Reads);
    }

    [Fact]
    public void Read_WhenTheGameHasNoManagerYet_IsNoManager()
    {
        _career.Set(FakeCareer.Game, "GameCurrentManager", ChannelAnswer.Null);

        var read = NewReader().Read();

        Assert.Equal(CurrentManagerRead.NoManager(), read);
        Assert.Equal(
            new[] { (FakeCareer.Game, "GameCurrentManager") },
            Interop.Reads.Single().Select(request => (request.Target, request.Property)));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData(" ", "")]
    public void Read_WhenFmHasOnlyReservedTheManagersRecord_IsNoManager(string name, string surname)
    {
        // As FM answers while the first manager of a new career is created: the record is there,
        // with its unique id, and has no names until the manager is added.
        var reserved = _career.AddPerson(index: 174_448, uid: 2_002_116_145, name, surname);
        _career.Set(FakeCareer.Game, "GameCurrentManager", InteropValue.FromReference(reserved));

        var read = NewReader().Read();

        Assert.Equal(CurrentManagerRead.NoManager(), read);
    }

    [Theory]
    [InlineData("Pochettino", "")]
    [InlineData("", "Pochettino")]
    public void Read_WhenTheManagerHasOneOfItsNames_IsAManager(string name, string surname)
    {
        var manager = _career.AddPerson(index: 174_448, uid: 2_002_116_145, name, surname);
        _career.Set(FakeCareer.Game, "GameCurrentManager", InteropValue.FromReference(manager));

        var read = NewReader().Read();

        Assert.Equal(CurrentManagerStatus.Read, read.Status);
        Assert.Equal(new PersonIdentity(2_002_116_145, name, surname), read.Manager);
    }

    [Fact]
    public void Read_ReturnsTheManagersIdentityAndRecordHint_AndRemembersWhereTheyAre()
    {
        var manager = _career.AddPerson(index: 509_600, uid: 2_000_123_456, "Ádám Kovács", "Kovács");
        _career.Set(FakeCareer.Game, "GameCurrentManager", InteropValue.FromReference(manager));

        var read = NewReader().Read();

        Assert.Equal(CurrentManagerStatus.Read, read.Status);
        Assert.Equal(new PersonIdentity(2_000_123_456, "Ádám Kovács", "Kovács"), read.Manager);
        Assert.Equal(509_600, read.RecordHint);
        Assert.Null(read.Error);
        Assert.True(_directory.TryGet(2_000_123_456, out var remembered));
        Assert.Equal(manager, remembered);

        // One read for the manager, one for who they are.
        Assert.Equal(2, Interop.Reads.Count);
        Assert.Equal(
            new[] { "IsPersonFemale", "Name", "Surname", "UniqueId" },
            Interop.Reads[1].Select(request => request.Property).OrderBy(name => name, StringComparer.Ordinal));
        Assert.All(Interop.Reads[1], request => Assert.Equal(manager, request.Target));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Read_ReturnsTheManagersPronouns_FromFmsFemaleFlag(bool isFemale)
    {
        var manager = _career.AddPerson(index: 509_600, uid: 2_000_123_456, "Ádám Kovács", "Kovács");
        _career.Set(manager, "IsPersonFemale", InteropValue.FromBoolean(isFemale));
        _career.Set(FakeCareer.Game, "GameCurrentManager", InteropValue.FromReference(manager));

        var read = NewReader().Read();

        Assert.Equal(CurrentManagerStatus.Read, read.Status);
        Assert.Equal(isFemale, read.IsFemale);
    }

    [Theory]
    [InlineData("unanswered")]
    [InlineData("empty")]
    [InlineData("failed")]
    [InlineData("another kind")]
    public void Read_WhenTheFemaleFlagIsNoYesOrNo_StillReadsTheManager_WithUnknownPronouns(string answer)
    {
        var manager = _career.AddPerson(index: 509_600, uid: 2_000_123_456, "Ádám Kovács", "Kovács");
        switch (answer)
        {
            case "empty":
                _career.Set(manager, "IsPersonFemale", InteropValue.Null);
                break;
            case "failed":
                _career.Set(manager, "IsPersonFemale", ChannelAnswer.Failed("FM did not answer in time."));
                break;
            case "another kind":
                _career.Set(manager, "IsPersonFemale", InteropValue.FromInteger(1));
                break;
        }

        _career.Set(FakeCareer.Game, "GameCurrentManager", InteropValue.FromReference(manager));

        var read = NewReader().Read();

        Assert.Equal(CurrentManagerStatus.Read, read.Status);
        Assert.Equal(2_000_123_456, read.Manager!.Uid);
        Assert.Null(read.IsFemale);
        Assert.Null(read.Error);
    }

    [Theory]
    [InlineData("unanswered")]
    [InlineData("failed")]
    [InlineData("unknown property")]
    [InlineData("invalid")]
    [InlineData("text")]
    [InlineData("a club")]
    [InlineData("a reference without a record")]
    public void Read_WhenTheManagerIsNotAReadablePersonReference_IsUnreadableWithTheReason(string shape)
    {
        _career.Set(FakeCareer.Game, "GameCurrentManager", shape switch
        {
            "unanswered" => ChannelAnswer.Unanswered("GameCurrentManager"),
            "failed" => ChannelAnswer.Failed("FM did not answer in time."),
            "unknown property" => ChannelAnswer.UnknownProperty("GameCurrentManager", "FM.UI.GameReference"),
            "invalid" => ChannelAnswer.Of(new InteropInvalidValue("FM's value could not be read: boom")),
            "text" => ChannelAnswer.Of(InteropValue.FromString("Ada Okafor")),
            "a club" => ChannelAnswer.Of(InteropValue.FromReference(_career.Club(10, "Ashby Rovers"))),
            _ => ChannelAnswer.Of(InteropValue.FromReference(FmReference.Create("FM.UI.PersonReference", (FourCharacterCode.Of("110 "), 28)))),
        });

        var read = NewReader().Read();

        Assert.Equal(CurrentManagerStatus.Unreadable, read.Status);
        Assert.Null(read.Manager);
        Assert.Null(read.RecordHint);
        Assert.False(string.IsNullOrWhiteSpace(read.Error));
        Assert.Contains("GameCurrentManager", read.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("UniqueId", "null")]
    [InlineData("UniqueId", "unanswered")]
    [InlineData("UniqueId", "zero")]
    [InlineData("Name", "null")]
    [InlineData("Name", "unanswered")]
    [InlineData("Surname", "null")]
    [InlineData("Surname", "number")]
    public void Read_WhenTheManagersIdentityCannotBeRead_IsUnreadable_AndNamesTheMember(string member, string shape)
    {
        var manager = _career.AddPerson(40, 9001, "Ada Okafor", "Okafor");
        _career.Set(FakeCareer.Game, "GameCurrentManager", InteropValue.FromReference(manager));
        _career.Set(manager, member, shape switch
        {
            "null" => ChannelAnswer.Null,
            "zero" => ChannelAnswer.Of(InteropValue.FromInteger(0)),
            "number" => ChannelAnswer.Of(InteropValue.FromInteger(7)),
            _ => ChannelAnswer.Unanswered(member),
        });

        var read = NewReader().Read();

        Assert.Equal(CurrentManagerStatus.Unreadable, read.Status);
        Assert.Null(read.Manager);
        Assert.Contains($"'{member}'", read.Error, StringComparison.Ordinal);
        Assert.False(_directory.TryGet(9001, out _));
    }

    [Fact]
    public void Read_ManagerNamedByAnotherClassOfReference_IsReadAtThePersonRecordItAddresses()
    {
        _career.AddPerson(40, 9001, "Ada Okafor", "Okafor");
        _career.Set(
            FakeCareer.Game,
            "GameCurrentManager",
            InteropValue.FromReference(FakeCareer.Record("FM.UI.DatabaseRecordReference", table: 1, index: 40)));

        var read = NewReader().Read();

        Assert.Equal(CurrentManagerRead.Read(new PersonIdentity(9001, "Ada Okafor", "Okafor"), 40), read);
        Assert.True(_directory.TryGet(9001, out var remembered));
        Assert.Equal(FakeCareer.PersonAt(40), remembered);
    }

    [Fact]
    public void Read_DoesNotNeedTheEligibilityFlags()
    {
        // The manager FM created is identified, not judged.
        var manager = FakeCareer.PersonAt(40);
        _career.Set(manager, "UniqueId", InteropValue.FromInteger(9001));
        _career.Set(manager, "Name", InteropValue.FromString("Ada Okafor"));
        _career.Set(manager, "Surname", InteropValue.FromString("Okafor"));
        _career.Set(FakeCareer.Game, "GameCurrentManager", InteropValue.FromReference(manager));

        var read = NewReader().Read();

        Assert.Equal(CurrentManagerRead.Read(new PersonIdentity(9001, "Ada Okafor", "Okafor"), 40), read);
    }

    private CurrentManagerReader NewReader() => new(Interop, _directory);
}
