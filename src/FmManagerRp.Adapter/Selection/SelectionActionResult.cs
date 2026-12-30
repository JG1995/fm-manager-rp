namespace FmManagerRp.Adapter.Selection;

public sealed record SelectionActionResult(bool Succeeded, string? Error)
{
    public static SelectionActionResult Ok() => new(true, null);

    public static SelectionActionResult Failed(string error) => new(false, error);
}
