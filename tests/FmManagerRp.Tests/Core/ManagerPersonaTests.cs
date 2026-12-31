using System;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.People;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class ManagerPersonaTests
{
    private const string NoName = "FM supplies no name for this person.";

    private const string SingleName =
        "FM supplies only a single name for this person, so the first and second name cannot be filled.";

    [Theory]
    [InlineData("Alex Morgan", "Morgan", "Alex", "Morgan")]
    [InlineData("Ádám Sebestyén", "Sebestyén", "Ádám", "Sebestyén")]
    [InlineData("Søren Ærø Ødegård", "Ærø Ødegård", "Søren", "Ærø Ødegård")]
    [InlineData("Mary Jane O'Neil", "O'Neil", "Mary Jane", "O'Neil")]
    [InlineData("久保 建英", "建英", "久保", "建英")]
    [InlineData("Ρήγας Φεραίος", "Φεραίος", "Ρήγας", "Φεραίος")]
    public void TryFromIdentity_NameEndingWithTheSurname_SplitsOffTheSurname(
        string name,
        string surname,
        string expectedFirstName,
        string expectedSecondName)
    {
        var succeeded = ManagerPersona.TryFromIdentity(new PersonIdentity(7, name, surname), out var persona, out var reason);

        Assert.True(succeeded);
        Assert.Null(reason);
        Assert.Equal(new ManagerPersona(expectedFirstName, expectedSecondName), persona);
        Assert.Equal(name, persona!.DisplayName);
    }

    [Theory]
    [InlineData("Pelé", "Nascimento")]
    [InlineData("Ronaldinho", "de Assis Moreira")]
    [InlineData("McSmith", "Smith")]
    [InlineData("john SMITH", "Smith")]
    [InlineData("孫興慜", "孫")]
    public void TryFromIdentity_NameKnownByAnotherNameThanTheSurname_UsesBothAsSupplied(string name, string surname)
    {
        var succeeded = ManagerPersona.TryFromIdentity(new PersonIdentity(7, name, surname), out var persona, out var reason);

        Assert.True(succeeded);
        Assert.Null(reason);
        Assert.Equal(new ManagerPersona(name, surname), persona);
    }

    [Theory]
    [InlineData("Ærø Ødegård", "Ærø", "Ødegård")]
    [InlineData("Jan Vennegoor of Hesselink", "Jan Vennegoor of", "Hesselink")]
    [InlineData("孫 興慜", "孫", "興慜")]
    public void TryFromIdentity_SurnameHoldingTheWholeName_SplitsAtTheLastSpace(
        string wholeName,
        string expectedFirstName,
        string expectedSecondName)
    {
        var succeeded = ManagerPersona.TryFromIdentity(
            new PersonIdentity(7, wholeName, wholeName),
            out var persona,
            out var reason);

        Assert.True(succeeded);
        Assert.Null(reason);
        Assert.Equal(new ManagerPersona(expectedFirstName, expectedSecondName), persona);
        Assert.Equal(wholeName, persona!.DisplayName);
    }

    [Theory]
    [InlineData("Neymar")]
    [InlineData("若林")]
    public void TryFromIdentity_SingleName_FailsWithTheReason(string singleName)
    {
        var succeeded = ManagerPersona.TryFromIdentity(
            new PersonIdentity(7, singleName, singleName),
            out var persona,
            out var reason);

        Assert.False(succeeded);
        Assert.Null(persona);
        Assert.Equal(SingleName, reason);
    }

    [Theory]
    [InlineData("", "Morgan")]
    [InlineData("Alex Morgan", "")]
    [InlineData("   ", "Morgan")]
    [InlineData("Alex Morgan", " \t ")]
    [InlineData("", "")]
    [InlineData(null, "Morgan")]
    [InlineData("Alex Morgan", null)]
    public void TryFromIdentity_MissingNameOrSurname_FailsWithTheReason(string? name, string? surname)
    {
        var succeeded = ManagerPersona.TryFromIdentity(new PersonIdentity(7, name!, surname!), out var persona, out var reason);

        Assert.False(succeeded);
        Assert.Null(persona);
        Assert.Equal(NoName, reason);
    }

    [Fact]
    public void TryFromIdentity_TrimsSurroundingWhitespaceBeforeApplyingTheRules()
    {
        Assert.True(ManagerPersona.TryFromIdentity(new PersonIdentity(7, "  Alex Morgan ", " Morgan  "), out var split, out _));
        Assert.True(ManagerPersona.TryFromIdentity(new PersonIdentity(7, "João  Silva", "Silva"), out var doubleSpace, out _));
        Assert.True(ManagerPersona.TryFromIdentity(new PersonIdentity(7, " Ærø  Ødegård ", "Ærø  Ødegård"), out var whole, out _));

        Assert.Equal(new ManagerPersona("Alex", "Morgan"), split);
        Assert.Equal(new ManagerPersona("João", "Silva"), doubleSpace);
        Assert.Equal(new ManagerPersona("Ærø", "Ødegård"), whole);
    }

    [Fact]
    public void TryFromIdentity_NeverNormalisesOrFoldsUnicode()
    {
        const string decomposedFirstName = "Jose\u0301";
        const string composedSurname = "M\u00FCller";
        const string decomposedSurname = "Mu\u0308ller";

        Assert.True(ManagerPersona.TryFromIdentity(
            new PersonIdentity(7, decomposedFirstName + " " + composedSurname, composedSurname),
            out var preserved,
            out _));
        Assert.True(ManagerPersona.TryFromIdentity(
            new PersonIdentity(7, "José " + decomposedSurname, composedSurname),
            out var differentForms,
            out _));

        Assert.Equal(decomposedFirstName, preserved!.FirstName);
        Assert.NotEqual("Jos\u00E9", preserved.FirstName);
        Assert.Equal(composedSurname, preserved.SecondName);
        Assert.Equal(new ManagerPersona("José " + decomposedSurname, composedSurname), differentForms);
    }

    [Fact]
    public void DisplayName_JoinsFirstAndSecondNameWithOneSpace()
    {
        Assert.Equal("Søren Ærø Ødegård", new ManagerPersona("Søren", "Ærø Ødegård").DisplayName);
    }

    [Fact]
    public void TryFromIdentity_NullIdentity_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ManagerPersona.TryFromIdentity(null!, out _, out _));
    }
}
