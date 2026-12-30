using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.Operations;
using FmManagerRp.Core.People;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class IdentityVerifierTests
{
    private static readonly PersonIdentity Original = new(100, "Alex", "Morgan", "Al");

    [Fact]
    public void VerifyManager_MatchingDistinctManager_Succeeds()
    {
        var result = IdentityVerifier.VerifyManager(Original, 200, new ManagerPersona("Alex", "Morgan"));

        Assert.True(result.Matches);
        Assert.Null(result.Error);
    }

    [Fact]
    public void VerifyManager_EqualUid_FailsClosed()
    {
        var result = IdentityVerifier.VerifyManager(Original, 100, new ManagerPersona("Alex", "Morgan"));

        Assert.False(result.Matches);
        Assert.Contains("UID", result.Error, System.StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Alexander", "Morgan")]
    [InlineData("Alex", "Morgans")]
    public void VerifyManager_MismatchedNameField_Fails(string firstName, string secondName)
    {
        var result = IdentityVerifier.VerifyManager(Original, 200, new ManagerPersona(firstName, secondName));

        Assert.False(result.Matches);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public void VerifyManager_UnicodeText_MustMatchExactly()
    {
        var original = new PersonIdentity(100, "José", "Müller", "若");
        var matching = IdentityVerifier.VerifyManager(original, 200, new ManagerPersona("José", "Müller"));
        var composed = IdentityVerifier.VerifyManager(original, 200, new ManagerPersona("Jose\u0301", "Müller"));

        Assert.True(matching.Matches);
        Assert.False(composed.Matches);
    }

    [Fact]
    public void VerifyManager_UncapturedCommonName_DoesNotBlockManagerPersona()
    {
        var result = IdentityVerifier.VerifyManager(Original, 200, new ManagerPersona("Alex", "Morgan"));

        Assert.True(result.Matches);
    }

    [Fact]
    public void VerifyManager_NonPositiveUid_FailsClosed()
    {
        var nonPositiveManager = IdentityVerifier.VerifyManager(Original, 0, new ManagerPersona("Alex", "Morgan"));
        var nonPositiveOriginal = IdentityVerifier.VerifyManager(
            new PersonIdentity(0, "Alex", "Morgan", "Al"),
            200,
            new ManagerPersona("Alex", "Morgan"));

        Assert.False(nonPositiveManager.Matches);
        Assert.False(nonPositiveOriginal.Matches);
    }
}
