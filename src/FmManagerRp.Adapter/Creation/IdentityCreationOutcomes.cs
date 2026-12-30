using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.Operations;

namespace FmManagerRp.Adapter.Creation;

public enum SelectionApplyStatus
{
    Applied = 1,
    Rejected = 2,
    Failed = 3,
}

public sealed record SelectionApplyOutcome(
    SelectionApplyStatus Status,
    ManagerPersona? Persona,
    OperationRecord? Operation,
    string? Error)
{
    public bool Succeeded => Status == SelectionApplyStatus.Applied;

    public static SelectionApplyOutcome Applied(ManagerPersona persona, OperationRecord operation) =>
        new(SelectionApplyStatus.Applied, persona, operation, null);

    public static SelectionApplyOutcome Rejected(string error) =>
        new(SelectionApplyStatus.Rejected, null, null, error);

    public static SelectionApplyOutcome Failed(
        string error,
        ManagerPersona? persona = null,
        OperationRecord? operation = null) =>
        new(SelectionApplyStatus.Failed, persona, operation, error);
}

public enum IdentityCreationStatus
{
    None = 0,
    Verified = 1,
    Failed = 2,
    Cancelled = 3,
    Abandoned = 4,
}

public sealed record IdentityCreationOutcome(
    IdentityCreationStatus Status,
    OperationRecord? Record,
    int? ManagerUid,
    bool OriginalUnchanged,
    string? Error)
{
    public bool Succeeded => Status == IdentityCreationStatus.Verified;

    public static IdentityCreationOutcome None() =>
        new(IdentityCreationStatus.None, null, null, true, null);
}
