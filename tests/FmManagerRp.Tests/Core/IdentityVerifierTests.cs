using System;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.Operations;
using FmManagerRp.Core.People;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class IdentityVerifierTests
{
    private const string NameMismatch = "The new manager's name does not match the selected person.";

    private static readonly PersonIdentity Original = new(100, "Alex Morgan", "Morgan");
    private static readonly ManagerPersona Expected = TestPeople.Persona("Alex", "Morgan");

    [Fact]
    public void VerifyManager_DistinctManagerWithTheExpectedNames_Succeeds()
    {
        var result = Verify(Original, Expected, new PersonIdentity(200, "Alex Morgan", "Morgan"));

        Assert.True(result.Matches);
        Assert.Null(result.Error);
    }

    [Fact]
    public void VerifyManager_ComparesTrimmedText()
    {
        var result = Verify(
            Original,
            TestPeople.Persona(" Alex", "Morgan "),
            new PersonIdentity(200, " Alex Morgan ", "Morgan  "));

        Assert.True(result.Matches);
    }

    [Fact]
    public void VerifyManager_EqualUid_FailsClosed()
    {
        var result = Verify(Original, Expected, new PersonIdentity(100, "Alex Morgan", "Morgan"));

        Assert.False(result.Matches);
        Assert.Equal("The created manager UID equals the original person UID.", result.Error);
    }

    [Theory]
    [InlineData("Alexander Morgan", "Morgan")]
    [InlineData("Alex Morgans", "Morgans")]
    [InlineData("Alex Morgan", "Alex Morgan")]
    [InlineData("Morgan", "Morgan")]
    [InlineData("alex morgan", "morgan")]
    [InlineData("", "")]
    [InlineData(null, null)]
    public void VerifyManager_ManagerNameOrSurnameDiffers_Fails(string? managerName, string? managerSurname)
    {
        var result = Verify(
            Original,
            Expected,
            new PersonIdentity(200, managerName!, managerSurname!));

        Assert.False(result.Matches);
        Assert.Equal(NameMismatch, result.Error);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData(" ", "Morgan")]
    [InlineData("Alex", "")]
    public void VerifyManager_ExpectedNamesIncomplete_FailsEvenWhenTheManagerNameIsEquallyEmpty(
        string expectedFirstName,
        string expectedSecondName)
    {
        var expected = TestPeople.Persona(expectedFirstName, expectedSecondName);

        var result = Verify(
            Original,
            expected,
            new PersonIdentity(200, expected.DisplayName, expectedSecondName));

        Assert.False(result.Matches);
        Assert.Equal(NameMismatch, result.Error);
    }

    [Fact]
    public void VerifyManager_DisplayNameInEitherOrder_Matches_BecauseFmOrdersItByItsOwnRules()
    {
        var original = new PersonIdentity(100, "Son Heung-Min", "Son");
        var expected = TestPeople.Persona("Heung-Min", "Son");

        var firstNameFirst = Verify(original, expected, new PersonIdentity(200, "Heung-Min Son", "Son"));
        var surnameFirst = Verify(original, expected, new PersonIdentity(200, "Son Heung-Min", "Son"));

        Assert.True(firstNameFirst.Matches);
        Assert.True(surnameFirst.Matches);
    }

    [Theory]
    [InlineData("Son Heung-Min Son", "Son")]
    [InlineData("Heung-Min", "Son")]
    [InlineData("Son", "Son")]
    [InlineData("Son  Heung-Min", "Son")]
    [InlineData("Heung-Min Son", "Heung-Min")]
    [InlineData("Son Heung-Min", "Heung-Min")]
    public void VerifyManager_AnythingButTheTwoNamesInEitherOrder_Fails(string managerName, string managerSurname)
    {
        var result = Verify(
            new PersonIdentity(100, "Son Heung-Min", "Son"),
            TestPeople.Persona("Heung-Min", "Son"),
            new PersonIdentity(200, managerName, managerSurname));

        Assert.False(result.Matches);
        Assert.Equal(NameMismatch, result.Error);
    }

    [Fact]
    public void VerifyManager_UnicodeText_MustMatchExactly()
    {
        var original = new PersonIdentity(100, "José Müller", "Müller");
        var expected = TestPeople.Persona("José", "Müller");

        var matching = Verify(original, expected, new PersonIdentity(200, "José Müller", "Müller"));
        var decomposed = Verify(
            original,
            expected,
            new PersonIdentity(200, "Jose\u0301 Müller", "Müller"));
        var transliterated = Verify(original, expected, new PersonIdentity(200, "Jose Muller", "Muller"));

        Assert.True(matching.Matches);
        Assert.False(decomposed.Matches);
        Assert.False(transliterated.Matches);
    }

    [Fact]
    public void VerifyManager_NonPositiveUid_FailsClosed()
    {
        var nonPositiveManager = Verify(Original, Expected, new PersonIdentity(0, "Alex Morgan", "Morgan"));
        var nonPositiveOriginal = Verify(
            Original with { Uid = -1 },
            Expected,
            new PersonIdentity(200, "Alex Morgan", "Morgan"));

        Assert.False(nonPositiveManager.Matches);
        Assert.False(nonPositiveOriginal.Matches);
        Assert.Contains("UID", nonPositiveManager.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void VerifyManager_PronounsThatAreKnownOnBothSidesAndDiffer_Fail(bool selected, bool manager)
    {
        var result = Verify(
            Original,
            Expected with { IsFemale = selected },
            new PersonIdentity(200, "Alex Morgan", "Morgan"),
            manager);

        Assert.False(result.Matches);
        Assert.Equal("The new manager's pronouns do not match the selected person.", result.Error);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(null, true)]
    [InlineData(null, false)]
    [InlineData(true, null)]
    [InlineData(false, null)]
    [InlineData(null, null)]
    public void VerifyManager_PronounsThatAgreeOrAreUnknownOnEitherSide_DoNotFail(bool? selected, bool? manager)
    {
        var result = Verify(
            Original,
            Expected with { IsFemale = selected },
            new PersonIdentity(200, "Alex Morgan", "Morgan"),
            manager);

        Assert.True(result.Matches);
    }

    [Fact]
    public void VerifyManager_NameAndPronounsBothDiffer_SaysTheName()
    {
        var result = Verify(
            Original,
            Expected with { IsFemale = true },
            new PersonIdentity(200, "Jo Bloggs", "Bloggs"),
            managerIsFemale: false);

        Assert.Equal(NameMismatch, result.Error);
    }

    [Fact]
    public void VerifyManager_NullArguments_Throw()
    {
        var manager = new PersonIdentity(200, "Alex Morgan", "Morgan");

        Assert.Throws<ArgumentNullException>(() => Verify(null!, Expected, manager));
        Assert.Throws<ArgumentNullException>(() => Verify(Original, null!, manager));
        Assert.Throws<ArgumentNullException>(() => Verify(Original, Expected, null!));
    }

    /// <summary>Verifies a manager whose pronouns are unknown unless a test says otherwise.</summary>
    private static IdentityVerificationResult Verify(
        PersonIdentity original,
        ManagerPersona expected,
        PersonIdentity manager,
        bool? managerIsFemale = null) =>
        IdentityVerifier.VerifyManager(original, expected, manager, managerIsFemale);
}
