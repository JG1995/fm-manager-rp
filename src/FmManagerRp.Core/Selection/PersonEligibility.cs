using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Selection;

public sealed record EligibilityDecision(bool IsEligible, string? Reason)
{
    public static EligibilityDecision Eligible() => new(true, null);

    public static EligibilityDecision Ineligible(string reason) => new(false, reason);
}

public static class PersonEligibility
{
    public static EligibilityDecision Evaluate(PersonRecord? person)
    {
        if (person is null)
        {
            return EligibilityDecision.Ineligible("The person's data is unreadable.");
        }

        var identity = person.Identity;
        if (identity is null || identity.Uid <= 0)
        {
            return EligibilityDecision.Ineligible("The person identifier is invalid.");
        }

        if (person.Traits is null)
        {
            return EligibilityDecision.Ineligible("The person's eligibility data is unavailable.");
        }

        if (person.Traits.IsGenerated)
        {
            return EligibilityDecision.Ineligible("Generated people cannot be selected.");
        }

        if (person.Traits.IsNewgen)
        {
            return EligibilityDecision.Ineligible("Newgens cannot be selected.");
        }

        if (person.Traits.IsHumanManaged)
        {
            return EligibilityDecision.Ineligible("Human-managed people cannot be selected.");
        }

        if (string.IsNullOrWhiteSpace(identity.FirstName) || string.IsNullOrWhiteSpace(identity.SecondName))
        {
            return EligibilityDecision.Ineligible("The person identity is incomplete.");
        }

        if (person.History is null)
        {
            return EligibilityDecision.Ineligible("The person's history is unreadable.");
        }

        return EligibilityDecision.Eligible();
    }
}
