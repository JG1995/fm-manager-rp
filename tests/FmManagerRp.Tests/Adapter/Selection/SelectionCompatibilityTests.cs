using System;
using FmManagerRp.Adapter.Selection;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class SelectionCompatibilityTests
{
    [Fact]
    public void CurrentRuntime_WithoutLiveProbe_FailsClosed()
    {
        var error = SelectionCompatibility.CurrentRuntime.Check(SelectionContractCatalog.Current);

        Assert.False(string.IsNullOrWhiteSpace(error));
        Assert.Contains("not supported", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Check_InjectedSupportedProbe_ReturnsSupported()
    {
        var contract = SelectionContractCatalog.Current;
        var compatibility = new SelectionCompatibility(
            new DelegateSelectionRuntimeProbe(() => SelectionContractResolution.Supported(contract)));

        Assert.Null(compatibility.Check(contract));
    }

    [Fact]
    public void Check_InjectedProbeReportsUnsupported_ReturnsProbeReasons()
    {
        var contract = SelectionContractCatalog.Current;
        var compatibility = new SelectionCompatibility(
            new DelegateSelectionRuntimeProbe(() =>
                SelectionContractResolution.Unsupported(new[] { "Unsupported game build '27.9'." })));

        var error = compatibility.Check(contract);

        Assert.Contains("27.9", error, StringComparison.Ordinal);
    }
}
