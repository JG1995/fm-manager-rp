using System;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.People;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class ManagerPersonaTests
{
    [Fact]
    public void FromPerson_MapsSelectedIdentityNamesWithoutUnicodeConversion()
    {
        var identity = new PersonIdentity(1007, "若林", "Sørensen", "レン");
        var person = new PersonRecord(
            identity,
            new PersonHistory(
                new[] { new PlayingHistoryEntry(2024, "Fútbol Ñandú", "Liga Única", 30, 12) },
                Array.Empty<NonPlayingHistoryEntry>()),
            new PersonTraits(false, false, false, true));

        var persona = ManagerPersona.FromPerson(person);

        Assert.Equal("若林", persona.FirstName);
        Assert.Equal("Sørensen", persona.SecondName);
        Assert.Equal(new ManagerPersona("若林", "Sørensen"), persona);
    }

    [Fact]
    public void FromPerson_MapsOnlyIdentityFieldsAndNotHistoryOrTraits()
    {
        var identity = new PersonIdentity(1011, "Åsa", "Öberg", "Åsa");
        var withHistory = new PersonRecord(
            identity,
            new PersonHistory(
                new[] { new PlayingHistoryEntry(2025, "Fictional United", "Fictional First", 10, 2) },
                new[] { new NonPlayingHistoryEntry(2024, "Scout", "Fictional United") }),
            new PersonTraits(true, false, false, false));
        var withoutHistory = new PersonRecord(identity, PersonHistory.Empty, PersonTraits.Real);

        Assert.Equal(ManagerPersona.FromPerson(withoutHistory), ManagerPersona.FromPerson(withHistory));
    }

    [Fact]
    public void FromPerson_NullPerson_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ManagerPersona.FromPerson(null!));
    }
}
