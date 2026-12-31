using FmManagerRp.Adapter.Interop;

namespace FmManagerRp.Adapter.Selection;

public sealed record InteropReadResult(bool Succeeded, InteropValue? Value, string? Error)
{
    public static InteropReadResult Success(InteropValue value) => new(true, value, null);

    public static InteropReadResult Failure(string error) => new(false, null, error);
}
