using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Selection;

public sealed record LiveSelectionValidation(bool Succeeded, PersonRecord? Person, string? Error)
{
    public static LiveSelectionValidation Valid(PersonRecord person) => new(true, person, null);

    public static LiveSelectionValidation Rejected(string error) => new(false, null, error);
}

/// <summary>
/// Revalidates a previously previewed person against the live new-career source.
/// Shared by selector confirmation and selection application so both reject the same states.
/// </summary>
public static class LiveSelectionRevalidator
{
    public static LiveSelectionValidation Revalidate(
        PersonRecord selected,
        PersonRecord? live,
        string? readError)
    {
        if (live is null)
        {
            const string unresolved = "The selected person no longer resolves in the live new-career source";
            return LiveSelectionValidation.Rejected(
                string.IsNullOrWhiteSpace(readError) ? unresolved + "." : $"{unresolved}: {readError}");
        }

        var eligibility = PersonEligibility.Evaluate(live);
        if (!eligibility.IsEligible)
        {
            return LiveSelectionValidation.Rejected(
                eligibility.Reason ?? "The selected person is not eligible.");
        }

        if (!PersonRecordComparer.KeepsIdentityAndHistoryOf(live, selected))
        {
            return LiveSelectionValidation.Rejected(
                "The selected person changed in the live new-career source. Review the selection again.");
        }

        return LiveSelectionValidation.Valid(live);
    }
}
