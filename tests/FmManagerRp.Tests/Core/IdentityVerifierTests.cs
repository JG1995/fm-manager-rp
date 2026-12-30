using FmManagerRp.Core.Operations;
using FmManagerRp.Core.People;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class IdentityVerifierTests
{
    private static readonly PersonIdentity Original = new(100, "Alex", "Morgan", "Al");

    [Fact]
    public void Verify_MatchingDistinctIdentity_Succeeds()
    {
        var result = IdentityVerifier.Verify(Original, new PersonIdentity(200, "Alex", "Morgan", "Al"));

        Assert.True(result.Matches);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Verify_EqualUid_FailsClosed()
    {
        var result = IdentityVerifier.Verify(Original, new PersonIdentity(100, "Alex", "Morgan", "Al"));

        Assert.False(result.Matches);
        Assert.Contains("UID", result.Error, System.StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Alexander", "Morgan", "Al")]
    [InlineData("Alex", "Morgans", "Al")]
    [InlineData("Alex", "Morgan", "Alexander")]
    public void Verify_MismatchedNameField_Fails(string firstName, string secondName, string commonName)
    {
        var result = IdentityVerifier.Verify(Original, new PersonIdentity(200, firstName, secondName, commonName));

        Assert.False(result.Matches);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public void Verify_UnicodeText_MustMatchExactly()
    {
        var original = new PersonIdentity(100, "José", "Müller", "若");
        var matching = IdentityVerifier.Verify(original, new PersonIdentity(200, "José", "Müller", "若"));
        var composed = IdentityVerifier.Verify(original, new PersonIdentity(200, "Jose\u0301", "Müller", "若"));

        Assert.True(matching.Matches);
        Assert.False(composed.Matches);
    }

    [Fact]
    public void Verify_NonPositiveUid_FailsClosed()
    {
        var result = IdentityVerifier.Verify(Original, new PersonIdentity(0, "Alex", "Morgan", "Al"));

        Assert.False(result.Matches);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }
}
