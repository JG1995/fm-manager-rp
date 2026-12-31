using System;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Operations;

public sealed record IdentityVerificationResult(bool Matches, string? Error)
{
    public static IdentityVerificationResult Success() => new(true, null);

    public static IdentityVerificationResult Failure(string error) => new(false, error);
}

/// <summary>
/// Checks that the manager FM created is a separate person who carries the names derived from the
/// original and, where both are known, its pronouns. Names are compared trimmed and otherwise
/// exactly as FM supplies them. FM orders a manager's display name by its own rules, so the two
/// names may stand in either order there.
/// </summary>
public static class IdentityVerifier
{
    internal const string NameMismatch = "The new manager's name does not match the selected person.";

    private const string PronounMismatch = "The new manager's pronouns do not match the selected person.";

    /// <param name="expected">The persona derived from the original: its names, and its pronouns when FM supplied them.</param>
    /// <param name="managerIsFemale">The manager's pronouns as FM reports them; null when it did not.</param>
    public static IdentityVerificationResult VerifyManager(
        PersonIdentity original,
        ManagerPersona expected,
        PersonIdentity manager,
        bool? managerIsFemale)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(manager);

        if (original.Uid <= 0 || manager.Uid <= 0)
        {
            return IdentityVerificationResult.Failure("Person UIDs must be positive identifiers.");
        }

        if (original.Uid == manager.Uid)
        {
            return IdentityVerificationResult.Failure("The created manager UID equals the original person UID.");
        }

        if (string.IsNullOrWhiteSpace(expected.FirstName)
            || string.IsNullOrWhiteSpace(expected.SecondName)
            || !SameText(manager.Surname, expected.SecondName)
            || !(SameText(manager.Name, expected.FirstName.Trim() + " " + expected.SecondName.Trim())
                || SameText(manager.Name, expected.SecondName.Trim() + " " + expected.FirstName.Trim())))
        {
            return IdentityVerificationResult.Failure(NameMismatch);
        }

        // Pronouns one side does not know are not compared: unknown is no mismatch.
        if (expected.IsFemale is { } selected && managerIsFemale is { } created && selected != created)
        {
            return IdentityVerificationResult.Failure(PronounMismatch);
        }

        return IdentityVerificationResult.Success();
    }

    private static bool SameText(string? actual, string expected) =>
        string.Equals((actual ?? string.Empty).Trim(), expected.Trim(), StringComparison.Ordinal);
}
