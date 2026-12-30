using System;
using FmManagerRp.Core.Compatibility;

namespace FmManagerRp.Adapter.Selection;

public sealed class SelectionCompatibility
{
    private readonly Func<SelectionContractResolution> _resolver;

    public SelectionCompatibility(Func<SelectionContractResolution> resolver)
    {
        _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
    }

    public static SelectionCompatibility CurrentRuntime { get; } = new(() =>
        SelectionContractCatalog.Resolve(
            SelectionContractCatalog.Current.GameBuild,
            SelectionContractCatalog.Current.Compatibility.RequiredInteropMembers));

    public string? Check(SelectionContract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);

        if (contract.Version != SelectionContractCatalog.CurrentVersion)
        {
            return $"Unsupported selection contract version {contract.Version}.";
        }

        var resolution = _resolver();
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
