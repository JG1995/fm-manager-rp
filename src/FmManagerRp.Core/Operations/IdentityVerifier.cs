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
/// original. Names are compared trimmed and otherwise exactly as FM supplies them.
/// </summary>
public static class IdentityVerifier
{
    private const string NameMismatch = "The new manager's name does not match the selected person.";

    public static IdentityVerificationResult VerifyManager(
        PersonIdentity original,
        ManagerPersona expectedNames,
        PersonIdentity manager)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(expectedNames);
        ArgumentNullException.ThrowIfNull(manager);

        if (original.Uid <= 0 || manager.Uid <= 0)
        {
            return IdentityVerificationResult.Failure("Person UIDs must be positive identifiers.");
        }

        if (original.Uid == manager.Uid)
        {
            return IdentityVerificationResult.Failure("The created manager UID equals the original person UID.");
        }

        if (string.IsNullOrWhiteSpace(expectedNames.FirstName)
            || string.IsNullOrWhiteSpace(expectedNames.SecondName)
            || !SameText(manager.Surname, expectedNames.SecondName)
            || !SameText(manager.Name, expectedNames.DisplayName))
        {
            return IdentityVerificationResult.Failure(NameMismatch);
        }

        return IdentityVerificationResult.Success();
    }

    private static bool SameText(string? actual, string expected) =>
        string.Equals((actual ?? string.Empty).Trim(), expected.Trim(), StringComparison.Ordinal);
}
