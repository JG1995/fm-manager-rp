using System;
using FmManagerRp.Core.Compatibility;

namespace FmManagerRp.Adapter.Selection;

public sealed class SelectionCompatibility
{
    private readonly ISelectionRuntimeProbe _probe;

    public SelectionCompatibility(ISelectionRuntimeProbe probe)
    {
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
    }

    public static SelectionCompatibility CurrentRuntime { get; } =
        new(UnavailableSelectionRuntimeProbe.Instance);

    public string? Check(SelectionContract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);

        if (contract.Version != SelectionContractCatalog.CurrentVersion)
        {
            return $"Unsupported selection contract version {contract.Version}.";
        }

        var resolution = _probe.Resolve();
        if (resolution.IsSupported
            && resolution.Contract is not null
            && resolution.Contract.Version == contract.Version
            && string.Equals(resolution.Contract.GameBuild, contract.GameBuild, StringComparison.Ordinal))
        {
            return null;
        }

        return resolution.Reasons.Count > 0
            ? string.Join(" ", resolution.Reasons)
            : "The existing-person operation is not supported by the running game build.";
    }
}
