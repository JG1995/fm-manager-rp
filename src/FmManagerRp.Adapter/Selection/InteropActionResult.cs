namespace FmManagerRp.Adapter.Selection;

public sealed record InteropActionResult(bool Succeeded, string? Error)
{
    public static InteropActionResult Ok() => new(true, null);

    public static InteropActionResult Failure(string error) => new(false, error);
}
