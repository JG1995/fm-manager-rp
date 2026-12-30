namespace FmManagerRp.Adapter.Selection;

public sealed record InteropActionResult(bool Succeeded, string? Error)
{
    public static InteropActionResult Ok() => new(true, null);

    public static InteropActionResult Failure(string error) => new(false, error);
}

public enum InteropCommitStatus
{
    Committed = 1,
    Rejected = 2,
    Unconfirmed = 3,
}

public sealed record InteropCommitResult(InteropCommitStatus Status, string? Error)
{
    public bool Succeeded => Status == InteropCommitStatus.Committed;

    public static InteropCommitResult Committed() => new(InteropCommitStatus.Committed, null);

    public static InteropCommitResult Rejected(string error) => new(InteropCommitStatus.Rejected, error);

    public static InteropCommitResult Unconfirmed(string error) => new(InteropCommitStatus.Unconfirmed, error);
}
