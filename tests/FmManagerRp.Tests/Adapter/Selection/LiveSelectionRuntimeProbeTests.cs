using System;
using System.Linq;
using FmManagerRp.Adapter.Selection;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class LiveSelectionRuntimeProbeTests
{
    [Fact]
    public void Resolve_KnownBuildAndAllRequiredMembers_ReturnsSupported()
    {
        var contract = SelectionContractCatalog.Current;
        var probe = new LiveSelectionRuntimeProbe(
            () => contract.GameBuild,
            _ => contract.Compatibility.RequiredInteropMembers.ToArray());

        var resolution = probe.Resolve();

        Assert.True(resolution.IsSupported);
        Assert.Same(contract, resolution.Contract);
        Assert.Empty(resolution.Reasons);
    }

    [Fact]
    public void Resolve_UnknownBuild_FailsClosedWithBuildReason()
    {
        var contract = SelectionContractCatalog.Current;
        var probe = new LiveSelectionRuntimeProbe(
            () => "27.9.0+1",
            _ => contract.Compatibility.RequiredInteropMembers.ToArray());

        var resolution = probe.Resolve();

        Assert.False(resolution.IsSupported);
        Assert.Contains("not supported", Assert.Single(resolution.Reasons), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("27.9.0+1", resolution.Reasons[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Resolve_MissingMember_FailsClosedWithMissingMemberReason()
    {
        var contract = SelectionContractCatalog.Current;
        var missing = contract.Compatibility.RequiredInteropMembers.First();
        var probe = new LiveSelectionRuntimeProbe(
            () => contract.GameBuild,
            _ => contract.Compatibility.RequiredInteropMembers.Skip(1).ToArray());

        var resolution = probe.Resolve();

        Assert.False(resolution.IsSupported);
        Assert.Contains("Missing required interop member", resolution.Reasons[0], StringComparison.Ordinal);
        Assert.Contains(missing, resolution.Reasons[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Resolve_UnreadableRuntime_FailsClosed()
    {
        var probe = new LiveSelectionRuntimeProbe(
            () => throw new InvalidOperationException("no game"),
            _ => throw new InvalidOperationException("no interop"));

        var resolution = probe.Resolve();

        Assert.False(resolution.IsSupported);
        Assert.NotEmpty(resolution.Reasons);
        Assert.Contains("not supported", resolution.Reasons[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Resolve_SupportedResolution_IsCached()
    {
        var contract = SelectionContractCatalog.Current;
        var calls = 0;
        var probe = new LiveSelectionRuntimeProbe(
            () =>
            {
                calls++;
                return contract.GameBuild;
            },
            _ => contract.Compatibility.RequiredInteropMembers.ToArray());

        probe.Resolve();
        probe.Resolve();

        Assert.Equal(1, calls);
    }
}
