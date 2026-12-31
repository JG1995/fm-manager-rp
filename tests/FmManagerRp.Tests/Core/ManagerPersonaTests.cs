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

    private const string CannotBeSplit = "FM's names for this person cannot be split into a first and a second name.";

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
    [InlineData("Son Heung-Min", "Son", "Heung-Min")]
    [InlineData("孫 興慜", "孫", "興慜")]
    [InlineData("Nagy Ádám László", "Nagy", "Ádám László")]
    [InlineData("de Assis Moreira Ronaldo", "de Assis Moreira", "Ronaldo")]
    public void TryFromIdentity_NameStartingWithTheSurname_TakesWhatFollowsAsTheFirstName(
        string name,
        string surname,
        string expectedFirstName)
    {
        // FM shows some people surname first.
        var succeeded = ManagerPersona.TryFromIdentity(new PersonIdentity(7, name, surname), out var persona, out var reason);

        Assert.True(succeeded);
        Assert.Null(reason);
        Assert.Equal((expectedFirstName, surname), Names(persona));
    }

    [Fact]
    public void TryFromIdentity_NameThatBothStartsAndEndsWithTheSurname_SplitsOffTheSurnameAtTheEnd()
    {
        Assert.True(ManagerPersona.TryFromIdentity(new PersonIdentity(7, "Li Li", "Li"), out var twice, out _));
        Assert.True(ManagerPersona.TryFromIdentity(new PersonIdentity(7, "Li Na Li", "Li"), out var around, out _));

        Assert.Equal(("Li", "Li"), Names(twice));
        Assert.Equal(("Li Na", "Li"), Names(around));
    }

    [Theory]
    [InlineData("Pelé", "Nascimento")]
    [InlineData("Ronaldinho", "de Assis Moreira")]
    [InlineData("McSmith", "Smith")]
    [InlineData("Smithson", "Smith")]
    [InlineData("john SMITH", "Smith")]
    [InlineData("孫興慜", "孫")]
    [InlineData("Jan Smith Jones", "Smith")]
    public void TryFromIdentity_NameThatDoesNotHoldTheSurnameAtEitherEnd_FailsInsteadOfInventingAFirstName(
        string name,
        string surname)
    {
        var succeeded = ManagerPersona.TryFromIdentity(new PersonIdentity(7, name, surname), out var persona, out var reason);

        Assert.False(succeeded);
        Assert.Null(persona);
        Assert.Equal(CannotBeSplit, reason);
    }

    [Theory]
    [InlineData("Neymar")]
    [InlineData("若林")]
    [InlineData("Ærø Ødegård")]
    [InlineData("Jan Vennegoor of Hesselink")]
    public void TryFromIdentity_NameThatIsTheSurname_FailsWithTheReason(string singleName)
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
        Assert.True(ManagerPersona.TryFromIdentity(new PersonIdentity(7, " Son  Heung-Min ", "Son "), out var surnameFirst, out _));

        Assert.Equal(("Alex", "Morgan"), Names(split));
        Assert.Equal(("João", "Silva"), Names(doubleSpace));
        Assert.Equal(("Heung-Min", "Son"), Names(surnameFirst));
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
        var differentFormsSplit = ManagerPersona.TryFromIdentity(
            new PersonIdentity(7, "José " + decomposedSurname, composedSurname),
            out _,
            out var differentFormsReason);

        Assert.Equal(decomposedFirstName, preserved!.FirstName);
        Assert.NotEqual("Jos\u00E9", preserved.FirstName);
        Assert.Equal(composedSurname, preserved.SecondName);

        // The same letters in another Unicode form are another text: the surname is not found in the name.
        Assert.False(differentFormsSplit);
        Assert.Equal(CannotBeSplit, differentFormsReason);
    }

    [Fact]
    public void DisplayName_JoinsFirstAndSecondNameWithOneSpace()
    {
        Assert.Equal("Søren Ærø Ødegård", TestPeople.Persona("Søren", "Ærø Ødegård").DisplayName);
    }

    [Fact]
    public void SurnameFirstDisplayName_JoinsSecondAndFirstNameWithOneSpace()
    {
        Assert.Equal("Son Heung-Min", TestPeople.Persona("Heung-Min", "Son").SurnameFirstDisplayName);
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
