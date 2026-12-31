using System;
using System.Collections.Generic;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Selection;

public sealed record PersonSearchResult(int Uid, PersonSummary Person, string DisplayName, string RoleContext);

/// <summary>
/// A person FM found who is not offered. <see cref="Unreadable"/> tells a person who could not be
/// read, of whom nothing is known, from one who was read and is not eligible.
/// </summary>
public sealed record ExcludedPerson(int Uid, string Reason, bool Unreadable);

public sealed record PersonSearchOutcome(
    IReadOnlyList<PersonSearchResult> Results,
    IReadOnlyList<ExcludedPerson> Excluded,
    bool Truncated);

/// <summary>
/// Turns the people FM found for a search text into selector rows. FM does the text matching and
/// supplies the order; this decides who may be shown and how a row describes its person.
/// </summary>
public static class PersonSearchQuery
{
    public const int MinimumQueryLength = 2;

    public static string NormalizeQuery(string? text) => (text ?? string.Empty).Trim();

    public static PersonSearchOutcome Evaluate(IReadOnlyList<PersonCandidate> candidates, bool truncated)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        var results = new List<PersonSearchResult>();
        var excluded = new List<ExcludedPerson>();
        var seenUids = new HashSet<int>();

        foreach (var candidate in candidates)
        {
            // A uid of 0 means the id itself could not be read, so such rows are never duplicates of each other.
            if (candidate is null || (candidate.Uid > 0 && !seenUids.Add(candidate.Uid)))
            {
                continue;
            }

            var exclusion = Exclusion(candidate);
            if (exclusion is not null)
            {
                excluded.Add(exclusion);
                continue;
            }

            var person = candidate.Person!;
            results.Add(new PersonSearchResult(
                candidate.Uid,
                person,
                person.Identity.Name,
                DescribeRole(person.Details, person.Traits)));
        }

        return new PersonSearchOutcome(results, excluded, truncated);
    }

    /// <summary>The person's job and club, as far as FM supplies them, and whether they are retired.</summary>
    public static string DescribeRole(PersonDetails? details, PersonTraits? traits)
    {
        var parts = new List<string>(3);
        if (!string.IsNullOrWhiteSpace(details?.Job))
        {
            parts.Add(details.Job);
        }

        if (!string.IsNullOrWhiteSpace(details?.Club))
        {
            parts.Add(details.Club);
        }

        if (parts.Count == 0)
        {
            parts.Add("No current role");
        }

        if (traits is { IsRetired: true })
        {
            parts.Add("Retired");
        }

        return string.Join(" · ", parts);
    }

    private static ExcludedPerson? Exclusion(PersonCandidate candidate)
    {
        // A row without a person, or with the reason its read failed, could not be read.
        if (!string.IsNullOrWhiteSpace(candidate.ReadError))
        {
            return new ExcludedPerson(candidate.Uid, candidate.ReadError, Unreadable: true);
        }

        var person = candidate.Person;
        if (person is null)
        {
            return new ExcludedPerson(candidate.Uid, PersonEligibility.Unreadable, Unreadable: true);
        }

        if (person.Identity is not null && person.Identity.Uid != candidate.Uid)
        {
            return new ExcludedPerson(candidate.Uid, "The person record does not match the selected UID.", Unreadable: false);
        }

        var eligibility = PersonEligibility.EvaluateSummary(person);
        return eligibility.IsEligible ? null : new ExcludedPerson(candidate.Uid, eligibility.Reason!, Unreadable: false);
    }
}
