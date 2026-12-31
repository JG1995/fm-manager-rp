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
        var result = IdentityVerifier.VerifyManager(Original, Expected, new PersonIdentity(200, "Alex Morgan", "Morgan"));

        Assert.True(result.Matches);
        Assert.Null(result.Error);
    }

    [Fact]
    public void VerifyManager_ComparesTrimmedText()
    {
        var result = IdentityVerifier.VerifyManager(
            Original,
            TestPeople.Persona(" Alex", "Morgan "),
            new PersonIdentity(200, " Alex Morgan ", "Morgan  "));

        Assert.True(result.Matches);
    }

    [Fact]
    public void VerifyManager_EqualUid_FailsClosed()
    {
        var result = IdentityVerifier.VerifyManager(Original, Expected, new PersonIdentity(100, "Alex Morgan", "Morgan"));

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
        var result = IdentityVerifier.VerifyManager(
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

        var result = IdentityVerifier.VerifyManager(
            Original,
            expected,
            new PersonIdentity(200, expected.DisplayName, expectedSecondName));

        Assert.False(result.Matches);
        Assert.Equal(NameMismatch, result.Error);
    }

    [Fact]
    public void VerifyManager_ManagerOfAPersonKnownByAnotherName_MatchesTheComposedDisplayName()
    {
        var original = new PersonIdentity(100, "Pelé", "Nascimento");
        var expected = TestPeople.Persona("Pelé", "Nascimento");

        var composed = IdentityVerifier.VerifyManager(original, expected, new PersonIdentity(200, "Pelé Nascimento", "Nascimento"));
        var copiedFromOriginal = IdentityVerifier.VerifyManager(original, expected, new PersonIdentity(200, "Pelé", "Nascimento"));

        Assert.True(composed.Matches);
        Assert.False(copiedFromOriginal.Matches);
    }

    [Fact]
    public void VerifyManager_UnicodeText_MustMatchExactly()
    {
        var original = new PersonIdentity(100, "José Müller", "Müller");
        var expected = TestPeople.Persona("José", "Müller");

        var matching = IdentityVerifier.VerifyManager(original, expected, new PersonIdentity(200, "José Müller", "Müller"));
        var decomposed = IdentityVerifier.VerifyManager(
            original,
            expected,
            new PersonIdentity(200, "Jose\u0301 Müller", "Müller"));
        var transliterated = IdentityVerifier.VerifyManager(original, expected, new PersonIdentity(200, "Jose Muller", "Muller"));

        Assert.True(matching.Matches);
        Assert.False(decomposed.Matches);
        Assert.False(transliterated.Matches);
    }

    [Fact]
    public void VerifyManager_NonPositiveUid_FailsClosed()
    {
        var nonPositiveManager = IdentityVerifier.VerifyManager(Original, Expected, new PersonIdentity(0, "Alex Morgan", "Morgan"));
        var nonPositiveOriginal = IdentityVerifier.VerifyManager(
            Original with { Uid = -1 },
            Expected,
            new PersonIdentity(200, "Alex Morgan", "Morgan"));

        Assert.False(nonPositiveManager.Matches);
        Assert.False(nonPositiveOriginal.Matches);
        Assert.Contains("UID", nonPositiveManager.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void VerifyManager_NullArguments_Throw()
    {
        var manager = new PersonIdentity(200, "Alex Morgan", "Morgan");

        Assert.Throws<ArgumentNullException>(() => IdentityVerifier.VerifyManager(null!, Expected, manager));
        Assert.Throws<ArgumentNullException>(() => IdentityVerifier.VerifyManager(Original, null!, manager));
        Assert.Throws<ArgumentNullException>(() => IdentityVerifier.VerifyManager(Original, Expected, null!));
    }
}
