namespace FmManagerRp.Adapter.Selection;

public sealed record SelectionReadResult<T>(bool Succeeded, T? Value, string? Error);

public static class SelectionResults
{
    public static SelectionReadResult<T> Success<T>(T value) => new(true, value, null);

    public static SelectionReadResult<T> Failure<T>(string error) => new(false, default, error);
}
