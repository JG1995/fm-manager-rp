using System;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.People;
using FmManagerRp.Tests.TestSupport;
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
        Assert.Equal((expectedFirstName, expectedSecondName), Names(persona));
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
        Assert.Equal((name, surname), Names(persona));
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
        Assert.Equal((expectedFirstName, expectedSecondName), Names(persona));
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

        Assert.Equal(("Alex", "Morgan"), Names(split));
        Assert.Equal(("João", "Silva"), Names(doubleSpace));
        Assert.Equal(("Ærø", "Ødegård"), Names(whole));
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
        Assert.Equal(("José " + decomposedSurname, composedSurname), Names(differentForms));
    }

    [Fact]
    public void DisplayName_JoinsFirstAndSecondNameWithOneSpace()
    {
        Assert.Equal("Søren Ærø Ødegård", TestPeople.Persona("Søren", "Ærø Ødegård").DisplayName);
    }

    [Fact]
    public void TryFromIdentity_NullIdentity_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ManagerPersona.TryFromIdentity(null!, out _, out _));
    }

    [Fact]
    public void TryFromIdentity_KnowsOnlyTheNames_SoEveryOtherFieldIsLeftToTheUser()
    {
        Assert.True(ManagerPersona.TryFromIdentity(new PersonIdentity(7, "Alex Morgan", "Morgan"), out var persona, out _));

        Assert.Null(persona!.IsFemale);
        Assert.False(persona.FillsDateOfBirth);
        Assert.Equal(
            new[] { PersonaField.Pronouns, PersonaField.DateOfBirth, PersonaField.Nationality, PersonaField.CityOfBirth },
            persona.LeftToUser);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TryFromPerson_WhoHasEverything_FillsPronounsAndDateOfBirth_AndLeavesNationalitiesAndCityToTheUser(bool isFemale)
    {
        var person = TestPeople.Record(7, "Ádám Sebestyén", "Sebestyén", details: new PersonDetails(
            DateOfBirth: "12.3.1990",
            Nationality: "Magyarország",
            SecondNationality: "Österreich",
            CityOfBirth: "Győr",
            IsFemale: isFemale));

        var succeeded = ManagerPersona.TryFromPerson(person, out var persona, out var reason);

        Assert.True(succeeded);
        Assert.Null(reason);
        Assert.Equal(("Ádám", "Sebestyén"), Names(persona));
        Assert.Equal(isFemale, persona!.IsFemale);
        Assert.True(persona.FillsDateOfBirth);
        Assert.Equal(
            new[] { PersonaField.Nationality, PersonaField.SecondNationality, PersonaField.CityOfBirth },
            persona.LeftToUser);
    }

    [Fact]
    public void TryFromPerson_WithoutASecondNationality_DoesNotNameOneForTheUser()
    {
        var person = TestPeople.Record(7, "Alex Morgan", "Morgan", details: new PersonDetails(
            DateOfBirth: "12.3.1990",
            Nationality: "Wales",
            SecondNationality: " ",
            IsFemale: true));

        Assert.True(ManagerPersona.TryFromPerson(person, out var persona, out _));

        Assert.Equal(new[] { PersonaField.Nationality, PersonaField.CityOfBirth }, persona!.LeftToUser);
    }

    [Fact]
    public void TryFromPerson_WhoseGenderIsUnknown_LeavesThePronounsToTheUser()
    {
        var person = TestPeople.Record(7, "Alex Morgan", "Morgan", details: new PersonDetails(DateOfBirth: "12.3.1990"));

        Assert.True(ManagerPersona.TryFromPerson(person, out var persona, out _));

        Assert.Null(persona!.IsFemale);
        Assert.True(persona.FillsDateOfBirth);
        Assert.Equal(
            new[] { PersonaField.Pronouns, PersonaField.Nationality, PersonaField.CityOfBirth },
            persona.LeftToUser);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void TryFromPerson_WithoutADateOfBirth_LeavesItToTheUser(string? dateOfBirth)
    {
        var person = TestPeople.Record(7, "Alex Morgan", "Morgan", details: new PersonDetails(
            DateOfBirth: dateOfBirth,
            IsFemale: false));

        Assert.True(ManagerPersona.TryFromPerson(person, out var persona, out _));

        Assert.False(persona!.IsFemale);
        Assert.False(persona.FillsDateOfBirth);
        Assert.Equal(
            new[] { PersonaField.DateOfBirth, PersonaField.Nationality, PersonaField.CityOfBirth },
            persona.LeftToUser);
    }

    [Fact]
    public void TryFromPerson_WithoutDetails_PlansTheNamesOnly()
    {
        Assert.True(ManagerPersona.TryFromPerson(TestPeople.Record(7, "Alex Morgan", "Morgan"), out var persona, out _));

        Assert.Equal(("Alex", "Morgan"), Names(persona));
        Assert.Null(persona!.IsFemale);
        Assert.False(persona.FillsDateOfBirth);
        Assert.Equal(
            new[] { PersonaField.Pronouns, PersonaField.DateOfBirth, PersonaField.Nationality, PersonaField.CityOfBirth },
            persona.LeftToUser);
    }

    [Theory]
    [InlineData("Neymar", "Neymar", SingleName)]
    [InlineData("", "Morgan", NoName)]
    public void TryFromPerson_WhoseNamesCannotBeFilled_FailsWithTheReasonOfTheNameRules(string name, string surname, string expected)
    {
        var person = TestPeople.Record(7, name, surname, details: new PersonDetails(DateOfBirth: "12.3.1990", IsFemale: true));

        var succeeded = ManagerPersona.TryFromPerson(person, out var persona, out var reason);

        Assert.False(succeeded);
        Assert.Null(persona);
        Assert.Equal(expected, reason);
    }

    [Fact]
    public void TryFromPerson_NullPerson_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ManagerPersona.TryFromPerson(null!, out _, out _));
    }

    [Theory]
    [InlineData(PersonaField.Pronouns, "Pronouns")]
    [InlineData(PersonaField.DateOfBirth, "Date of birth")]
    [InlineData(PersonaField.Nationality, "Nationality")]
    [InlineData(PersonaField.SecondNationality, "Second nationality")]
    [InlineData(PersonaField.CityOfBirth, "City of birth")]
    public void EveryField_HasTheLabelTheUserReads(PersonaField field, string expected)
    {
        Assert.Equal(expected, field.Label());
    }

    [Fact]
    public void Fields_AreOrderedAsFmsScreensShowThem()
    {
        Assert.Equal(
            new[]
            {
                PersonaField.Pronouns,
                PersonaField.DateOfBirth,
                PersonaField.Nationality,
                PersonaField.SecondNationality,
                PersonaField.CityOfBirth,
            },
            Enum.GetValues<PersonaField>());
        Assert.Throws<ArgumentOutOfRangeException>(() => ((PersonaField)99).Label());
    }

    [Fact]
    public void UnfilledLabels_AreWhatThePlanLeavesToTheUserAndWhatFmRefused_InTheOrderOfFmsScreens()
    {
        var persona = TestPeople.Persona(
            "Alex",
            "Morgan",
            isFemale: true,
            fillsDateOfBirth: true,
            PersonaField.Nationality,
            PersonaField.CityOfBirth);

        Assert.Equal(new[] { "Nationality", "City of birth" }, persona.UnfilledLabels(Array.Empty<PersonaField>()));
        Assert.Equal(
            new[] { "Pronouns", "Date of birth", "Nationality", "City of birth" },
            persona.UnfilledLabels(new[] { PersonaField.DateOfBirth, PersonaField.Pronouns }));
        Assert.Equal(
            new[] { "Date of birth", "Nationality", "City of birth" },
            persona.UnfilledLabels(new[] { PersonaField.CityOfBirth, PersonaField.DateOfBirth, PersonaField.DateOfBirth }));
    }

    private static (string FirstName, string SecondName) Names(ManagerPersona? persona) =>
        (persona!.FirstName, persona.SecondName);
}
