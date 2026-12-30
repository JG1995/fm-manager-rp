using System;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Operations;

public sealed record IdentityVerificationResult(bool Matches, string? Error)
{
    public static IdentityVerificationResult Success() => new(true, null);

    public static IdentityVerificationResult Failure(string error) => new(false, error);
}

public static class IdentityVerifier
{
    public static IdentityVerificationResult Verify(PersonIdentity requested, PersonIdentity readback)
    {
        if (requested is null)
        {
            throw new ArgumentNullException(nameof(requested));
        }

        if (readback is null)
        {
            throw new ArgumentNullException(nameof(readback));
        }

        if (requested.Uid <= 0 || readback.Uid <= 0)
        {
            return IdentityVerificationResult.Failure("Person UIDs must be positive identifiers.");
        }

        if (requested.Uid == readback.Uid)
        {
            return IdentityVerificationResult.Failure("The new manager must have a UID distinct from the original person.");
        }

        if (!string.Equals(requested.FirstName, readback.FirstName, StringComparison.Ordinal)
            || !string.Equals(requested.SecondName, readback.SecondName, StringComparison.Ordinal)
            || !string.Equals(requested.CommonName, readback.CommonName, StringComparison.Ordinal))
        {
            return IdentityVerificationResult.Failure("The new manager identity does not match the selected person.");
        }

        return IdentityVerificationResult.Success();
    }
}
