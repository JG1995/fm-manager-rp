using System;
using System.Collections.Generic;
using System.Globalization;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Selection;

public sealed record PersonSearchResult(int Uid, PersonRecord Person, string DisplayName, string RoleContext);

public sealed record ExcludedPerson(int Uid, string Reason);

public sealed record PersonSearchOutcome(
    IReadOnlyList<PersonSearchResult> Results,
    IReadOnlyList<ExcludedPerson> Excluded);

public static class PersonSearchQuery
{
    public static PersonSearchOutcome Search(IReadOnlyList<PersonCandidate> candidates, string? searchText)
    {
        if (candidates is null)
        {
            throw new ArgumentNullException(nameof(candidates));
        }

        var query = (searchText ?? string.Empty).Trim();
        var results = new List<PersonSearchResult>();
        var excluded = new List<ExcludedPerson>();

        foreach (var candidate in candidates)
        {
            if (candidate is null)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(candidate.ReadError))
            {
                excluded.Add(new ExcludedPerson(candidate.Uid, candidate.ReadError!));
                continue;
            }

            if (candidate.Person is null)
            {
                excluded.Add(new ExcludedPerson(candidate.Uid, "The person's data is unreadable."));
                continue;
            }

            if (candidate.Person.Identity is null)
            {
                excluded.Add(new ExcludedPerson(candidate.Uid, "The person identifier is invalid."));
                continue;
            }

            if (candidate.Person.Identity.Uid != candidate.Uid)
            {
                excluded.Add(new ExcludedPerson(candidate.Uid, "The person record does not match the selected UID."));
                continue;
            }

            var eligibility = PersonEligibility.Evaluate(candidate.Person);
            if (!eligibility.IsEligible)
            {
                excluded.Add(new ExcludedPerson(candidate.Uid, eligibility.Reason!));
                continue;
            }

            if (query.Length > 0 && !Matches(candidate.Person, query))
            {
                continue;
            }

            results.Add(new PersonSearchResult(
                candidate.Uid,
                candidate.Person,
                BuildDisplayName(candidate.Person.Identity),
                BuildRoleContext(candidate.Person.History!)));
        }

        return new PersonSearchOutcome(results, excluded);
    }

    private static bool Matches(PersonRecord person, string query)
    {
        var identity = person.Identity;
        return Contains(identity.FirstName, query)
            || Contains(identity.SecondName, query)
            || Contains(identity.CommonName, query)
            || Contains(string.Concat(identity.FirstName, " ", identity.SecondName), query)
            || Contains(identity.Uid.ToString(CultureInfo.InvariantCulture), query);
    }

    private static bool Contains(string? value, string query)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        return CultureInfo.InvariantCulture.CompareInfo.IndexOf(
            value,
            query,
            CompareOptions.IgnoreCase) >= 0;
    }

    private static string BuildDisplayName(PersonIdentity identity) =>
        string.Concat(identity.FirstName, " ", identity.SecondName).Trim();

    private static string BuildRoleContext(PersonHistory history)
    {
        PlayingHistoryEntry? latestPlaying = null;
        foreach (var entry in history.Playing)
        {
            if (latestPlaying is null || entry.Year > latestPlaying.Year)
            {
                latestPlaying = entry;
            }
        }

        NonPlayingHistoryEntry? latestNonPlaying = null;
        foreach (var entry in history.NonPlaying)
        {
            if (latestNonPlaying is null || entry.Year > latestNonPlaying.Year)
            {
                latestNonPlaying = entry;
            }
        }

        if (latestPlaying is null && latestNonPlaying is null)
        {
            return "No history recorded";
        }

        if (latestNonPlaying is null
            || (latestPlaying is not null && latestPlaying.Year >= latestNonPlaying.Year))
        {
            return FormatRole("Player", latestPlaying!.Club, latestPlaying.Year);
        }

        return FormatRole(
            string.IsNullOrWhiteSpace(latestNonPlaying.Role) ? "Non-playing" : latestNonPlaying.Role,
            latestNonPlaying.Club,
            latestNonPlaying.Year);
    }

    private static string FormatRole(string role, string? club, int year)
    {
        var yearText = year.ToString(CultureInfo.InvariantCulture);
        if (string.IsNullOrWhiteSpace(club))
        {
            return string.Concat(role, " (", yearText, ")");
        }

        return string.Concat(role, " · ", club, " (", yearText, ")");
    }
}
