using FmManagerRp.Adapter.Selection;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class CompatibilityGateTests
{
    private static readonly CompatibilityProfile Profile = new(
        new[] { "27.1" },
        new[] { "PersonReader.Read", "ManagerCreator.Create" });

    [Fact]
    public void Evaluate_SupportedBuildAndAllMembers_IsSupported()
    {
        var gate = new CompatibilityGate(Profile);

        var result = gate.Evaluate("27.1", new[] { "PersonReader.Read", "ManagerCreator.Create" });

        Assert.True(result.IsSupported);
        Assert.Empty(result.Reasons);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("27.2")]
    public void Evaluate_UnknownOrMissingBuild_FailsClosed(string? build)
    {
        var gate = new CompatibilityGate(Profile);

        var result = gate.Evaluate(build, new[] { "PersonReader.Read", "ManagerCreator.Create" });

        Assert.False(result.IsSupported);
        Assert.Contains(result.Reasons, reason => reason.Contains("build", System.StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Evaluate_MissingRequiredMember_FailsClosedWithReason()
    {
        var gate = new CompatibilityGate(Profile);

        var result = gate.Evaluate("27.1", new[] { "PersonReader.Read" });

        Assert.False(result.IsSupported);
        Assert.Contains(result.Reasons, reason => reason.Contains("ManagerCreator.Create", System.StringComparison.Ordinal));
    }

    [Fact]
    public void Evaluate_MissingResolvedMemberSet_FailsClosed()
    {
        var gate = new CompatibilityGate(Profile);

        var result = gate.Evaluate("27.1", null!);

        Assert.False(result.IsSupported);
        Assert.NotEmpty(result.Reasons);
    }

    [Fact]
    public void Evaluate_EmptySupportedBuilds_FailsClosed()
    {
        var gate = new CompatibilityGate(new CompatibilityProfile(System.Array.Empty<string>(), new[] { "Member" }));

        var result = gate.Evaluate("27.1", new[] { "Member" });

        Assert.False(result.IsSupported);
        Assert.NotEmpty(result.Reasons);
    }

    [Fact]
    public void Evaluate_EmptyRequiredMembers_FailsClosed()
    {
        var gate = new CompatibilityGate(new CompatibilityProfile(new[] { "27.1" }, System.Array.Empty<string>()));

        var result = gate.Evaluate("27.1", new[] { "Member" });

        Assert.False(result.IsSupported);
        Assert.NotEmpty(result.Reasons);
    }

    [Fact]
    public void Evaluate_RevalidatesAfterGameUpdate()
    {
        var gate = new CompatibilityGate(Profile);

        Assert.True(gate.Evaluate("27.1", new[] { "PersonReader.Read", "ManagerCreator.Create" }).IsSupported);
        Assert.False(gate.Evaluate("27.11", new[] { "PersonReader.Read", "ManagerCreator.Create" }).IsSupported);
    }
}
