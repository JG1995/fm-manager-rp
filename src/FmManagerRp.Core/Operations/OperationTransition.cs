namespace FmManagerRp.Core.Operations;

public sealed record OperationTransition(bool Succeeded, OperationRecord? Record, string? Error)
{
    public static OperationTransition Accepted(OperationRecord record) => new(true, record, null);

    public static OperationTransition Rejected(string error) => new(false, null, error);
}
