using System;

namespace FmManagerRp.Adapter.Selection;

public interface ISelectionRuntimeProbe
{
    SelectionContractResolution Resolve();
}

public sealed class DelegateSelectionRuntimeProbe : ISelectionRuntimeProbe
{
    private readonly Func<SelectionContractResolution> _resolve;

    public DelegateSelectionRuntimeProbe(Func<SelectionContractResolution> resolve)
    {
        _resolve = resolve ?? throw new ArgumentNullException(nameof(resolve));
    }

    public SelectionContractResolution Resolve() => _resolve();
}

public sealed class UnavailableSelectionRuntimeProbe : ISelectionRuntimeProbe
{
    public static UnavailableSelectionRuntimeProbe Instance { get; } = new();

    private UnavailableSelectionRuntimeProbe()
    {
    }

    public SelectionContractResolution Resolve() =>
        SelectionContractResolution.Unsupported(new[]
        {
            "The existing-person operation is not supported because no live game runtime compatibility probe is available.",
        });
}
