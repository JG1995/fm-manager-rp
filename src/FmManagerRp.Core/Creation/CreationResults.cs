namespace FmManagerRp.Core.Creation;

public sealed record CreationReadResult<T>(bool Succeeded, T? Value, string? Error)
{
    public static CreationReadResult<T> Success(T value) => new(true, value, null);

    public static CreationReadResult<T> Failure(string error) => new(false, default, error);
}

public sealed record CreationActionResult(bool Succeeded, string? Error)
{
    public static CreationActionResult Ok() => new(true, null);

    public static CreationActionResult Failed(string error) => new(false, error);
}

public enum ManagerCommitStatus
{
    Committed = 1,
    Rejected = 2,
    Unconfirmed = 3,
}

public sealed record ManagerCommitResult(ManagerCommitStatus Status, string? Error)
{
    public bool Succeeded => Status == ManagerCommitStatus.Committed;

    public static ManagerCommitResult Committed() => new(ManagerCommitStatus.Committed, null);

    public static ManagerCommitResult Rejected(string error) => new(ManagerCommitStatus.Rejected, error);

    public static ManagerCommitResult Unconfirmed(string error) => new(ManagerCommitStatus.Unconfirmed, error);
}

public enum CreatedManagerUidReadStatus
{
    Read = 1,
    Missing = 2,
    Invalid = 3,
    Unreadable = 4,
}

public sealed record CreatedManagerUidReadResult(
    CreatedManagerUidReadStatus Status,
    int? Uid,
    string? Error)
{
    public static CreatedManagerUidReadResult Read(int uid) =>
        new(CreatedManagerUidReadStatus.Read, uid, null);

    public static CreatedManagerUidReadResult Missing(string? error = null) =>
        new(CreatedManagerUidReadStatus.Missing, null, error);

    public static CreatedManagerUidReadResult Invalid(string error) =>
        new(CreatedManagerUidReadStatus.Invalid, null, error);

    public static CreatedManagerUidReadResult Unreadable(string error) =>
        new(CreatedManagerUidReadStatus.Unreadable, null, error);
}
