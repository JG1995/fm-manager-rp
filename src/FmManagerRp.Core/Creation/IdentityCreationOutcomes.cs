using System;
using System.Collections.Generic;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.Operations;

namespace FmManagerRp.Core.Creation;

public enum SelectionApplyStatus
{
    Applied = 1,
    Rejected = 2,
    Failed = 3,
}

/// <summary>
/// What applying a selection did. <see cref="UnfilledFields"/> names, as the user reads them, the
/// fields the user fills in themselves: those the persona leaves to them and those FM did not take.
/// </summary>
public sealed record SelectionApplyOutcome(
    SelectionApplyStatus Status,
    ManagerPersona? Persona,
    OperationRecord? Operation,
    IReadOnlyList<string> UnfilledFields,
    string? Error)
{
    public bool Succeeded => Status == SelectionApplyStatus.Applied;

    public static SelectionApplyOutcome Applied(
        ManagerPersona persona,
        OperationRecord operation,
        IReadOnlyList<string> unfilledFields) =>
        new(SelectionApplyStatus.Applied, persona, operation, unfilledFields, null);

    public static SelectionApplyOutcome Rejected(string error) =>
        new(SelectionApplyStatus.Rejected, null, null, Array.Empty<string>(), error);

    public static SelectionApplyOutcome Failed(
        string error,
        ManagerPersona? persona = null,
        OperationRecord? operation = null) =>
        new(SelectionApplyStatus.Failed, persona, operation, Array.Empty<string>(), error);
}

public enum IdentityCreationStatus
{
    None = 0,
    Verified = 1,
    Failed = 2,
    Cancelled = 3,
    Abandoned = 4,

    /// <summary>FM has not created the manager yet; asking again later is expected, not a failure.</summary>
    AwaitingManager = 5,

    /// <summary>
    /// FM could not be read. Nothing was decided and the journal is as it was, so asking again can
    /// still decide the operation; this is no failure of the operation.
    /// </summary>
    Unreadable = 6,
}

/// <summary>
/// What became of the journaled identity operation. <see cref="Record"/> is the operation as the
/// journal holds it now, or as it was when it was abandoned. <see cref="OriginalUnchanged"/> is true
/// only when a live read of the original supports it.
/// </summary>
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
