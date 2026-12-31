using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Selection;

public sealed record EligibilityDecision(bool IsEligible, string? Reason)
{
    public static EligibilityDecision Eligible() => new(true, null);

    public static EligibilityDecision Ineligible(string reason) => new(false, reason);
}

/// <summary>
/// Decides whether a person may become the manager's identity. A search row is judged before its
/// history is read; the full record must also have a readable history, which may be empty.
/// </summary>
public static class PersonEligibility
{
    internal const string Unreadable = "The person's data is unreadable.";

    public static EligibilityDecision EvaluateSummary(PersonSummary? person) =>
        person is null
            ? EligibilityDecision.Ineligible(Unreadable)
            : EvaluateIdentity(person.Identity, person.Traits);

    public static EligibilityDecision Evaluate(PersonRecord? person)
    {
        if (person is null)
        {
            return EligibilityDecision.Ineligible(Unreadable);
        }

        var decision = EvaluateIdentity(person.Identity, person.Traits);
        if (!decision.IsEligible)
        {
            return decision;
        }

        return person.History is null
            ? EligibilityDecision.Ineligible("The person's history is unreadable.")
            : decision;
    }

    private static EligibilityDecision EvaluateIdentity(PersonIdentity? identity, PersonTraits? traits)
    {
        if (identity is null || identity.Uid <= 0)
        {
            return EligibilityDecision.Ineligible("The person identifier is invalid.");
        }

        if (traits is null)
        {
            return EligibilityDecision.Ineligible("The person's eligibility data is unavailable.");
        }

        if (traits.IsGenerated)
        {
            return EligibilityDecision.Ineligible("Generated people cannot be selected.");
        }

        if (traits.IsNewgen)
        {
            return EligibilityDecision.Ineligible("Newgens cannot be selected.");
        }

        if (traits.IsHumanManaged)
        {
            return EligibilityDecision.Ineligible("Human-managed people cannot be selected.");
        }

        return ManagerPersona.TryFromIdentity(identity, out _, out var namingReason)
            ? EligibilityDecision.Eligible()
            : EligibilityDecision.Ineligible(namingReason!);
    }
}
