using FmManagerRp.Adapter.Fm;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Fm;

public sealed class FmSelectionBridgeTests
{
    [Fact]
    public void ResolveCreatedManagerUid_PersonaReadFailureWithoutHumanFallback_IsUnreadableFailure()
    {
        var result = FmSelectionBridge.ResolveCreatedManagerUid(
            InteropReadResult.Failure("The manager-creation persona is not available."),
            0);

        Assert.False(result.Succeeded);
        Assert.Contains("persona", result.Error, System.StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ResolveCreatedManagerUid_PersonaReadFailureWithHumanFallback_UsesHumanManager()
    {
        var result = FmSelectionBridge.ResolveCreatedManagerUid(
            InteropReadResult.Failure("The manager-creation persona is not available."),
            1234);

        Assert.True(result.Succeeded);
        Assert.Equal(InteropValue.FromInteger(1234), result.Value);
    }

    [Fact]
    public void ResolveCreatedManagerUid_SuccessfulUnsetPersonaUid_IsMissing()
    {
        var nullResult = FmSelectionBridge.ResolveCreatedManagerUid(
            InteropReadResult.Success(InteropValue.Null),
            0);
        var zeroResult = FmSelectionBridge.ResolveCreatedManagerUid(
            InteropReadResult.Success(InteropValue.FromInteger(0)),
            0);

        Assert.True(nullResult.Succeeded);
        Assert.Equal(InteropValue.Null, nullResult.Value);
        Assert.True(zeroResult.Succeeded);
        Assert.Equal(InteropValue.Null, zeroResult.Value);
    }

    [Fact]
    public void ResolveCreatedManagerUid_ReadablePositivePersonaUid_ReturnsUid()
    {
        var result = FmSelectionBridge.ResolveCreatedManagerUid(
            InteropReadResult.Success(InteropValue.FromInteger(501)),
            0);

        Assert.True(result.Succeeded);
        Assert.Equal(InteropValue.FromInteger(501), result.Value);
    }
}
