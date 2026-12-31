using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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

    /// <summary>The words for what applying the selection of <paramref name="name"/> did.</summary>
    public string Describe(string name)
    {
        if (!Succeeded)
        {
            return Error ?? "The selection could not be applied.";
        }

        return UnfilledFields.Count == 0
            ? $"Filled from {name}. Review the fields and continue as usual."
            : $"Filled from {name}. Pick {Listed(UnfilledFields)} yourself, review the rest, and continue as usual.";
    }

    private static string Listed(IReadOnlyList<string> items) =>
        items.Count == 1
            ? items[0]
            : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];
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

    /// <summary>
    /// The words for a manager FM has not reported for as long as <paramref name="waited"/>: nothing
    /// was decided, and the operation waits for the next load or continue.
    /// </summary>
    public static string DescribeNoManagerReported(TimeSpan waited) =>
        "FM did not report the new manager within "
        + Math.Round(waited.TotalMinutes).ToString(CultureInfo.InvariantCulture)
        + " minutes. The existing-person operation stays pending and is checked again when the career is loaded or continued.";

    /// <summary>The words for this outcome, or null when there is nothing to tell.</summary>
    public string? Describe() => Status switch
    {
        // "Unchanged" is said only when a live read in this session supports it.
        IdentityCreationStatus.Verified => OriginalUnchanged
            ? "Manager identity verified. The original person is unchanged and the operation is ready for history transfer."
            : "Manager identity verified. The operation is ready for history transfer.",
        IdentityCreationStatus.Failed => "Identity creation failed: " + (Error ?? "no reason was given."),
        IdentityCreationStatus.Cancelled => OriginalUnchanged
            ? "Manager creation was cancelled; the original person is unchanged."
            : "Manager creation was cancelled; no existing-person operation is pending.",

        // Nothing was cancelled just now: FM closed before it created the manager, or the
        // manager it has was created without the selection.
        IdentityCreationStatus.Abandoned => OriginalUnchanged
            ? "The existing-person selection was not used for a manager and is no longer pending; the original person is unchanged."
            : "An earlier existing-person selection was not used for a manager and is no longer pending.",

        // Nothing was decided, so this is no failure of the operation and is not worded as one.
        IdentityCreationStatus.Unreadable =>
            "The new manager could not be checked yet: "
            + (string.IsNullOrWhiteSpace(Error) ? "FM could not be read" : Error.TrimEnd('.', ' '))
            + ". It is checked again when the career is loaded or continued.",

        // FM also adds and aborts managers this plugin has no part in.
        _ => null,
    };
}
