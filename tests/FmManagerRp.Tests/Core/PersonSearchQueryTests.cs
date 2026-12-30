using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class PersonSearchQueryTests
{
    [Fact]
    public void Search_BlankText_ReturnsAllEligibleInOrderAndExcludesIneligibleWithReasons()
    {
        var candidates = new[]
        {
            Candidate(10, "Álex", "Sørensen", "Álex", PersonTraits.Real),
            Candidate(11, "Genny", "Generated", string.Empty, new PersonTraits(true, false, false, false)),
            Candidate(12, "Neo", "Newgen", string.Empty, new PersonTraits(false, true, false, false)),
            Candidate(13, "Hugo", "Manager", string.Empty, new PersonTraits(false, false, true, false)),
            PersonCandidate.Unreadable(14, "Person 14 member 'FirstName' is missing."),
            Candidate(15, "Retired", "Real", "Retired Real", new PersonTraits(false, false, false, true)),
        };

        var outcome = PersonSearchQuery.Search(candidates, "   ");

        Assert.Equal(new[] { 10, 15 }, outcome.Results.Select(result => result.Uid));
        Assert.Equal(4, outcome.Excluded.Count);
        Assert.Contains(outcome.Excluded, item => item.Uid == 11 && item.Reason.Contains("generated", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(outcome.Excluded, item => item.Uid == 12 && item.Reason.Contains("newgen", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(outcome.Excluded, item => item.Uid == 13 && item.Reason.Contains("human-managed", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(outcome.Excluded, item => item.Uid == 14 && item.Reason.Contains("FirstName", StringComparison.Ordinal));
    }

    [Fact]
    public void Search_PersonWithNullIdentity_IsExcludedInsteadOfThrowing()
    {
        var candidates = new[]
        {
            new PersonCandidate(60, new PersonRecord(null!, PersonHistory.Empty, PersonTraits.Real), null),
        };

        var outcome = PersonSearchQuery.Search(candidates, string.Empty);

        Assert.Empty(outcome.Results);
        var excluded = Assert.Single(outcome.Excluded);
        Assert.Equal(60, excluded.Uid);
        Assert.Contains("identifier", excluded.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Search_TextFiltersByIdentityCaseInsensitivelyAndPreservesUnicode()
    {
        var candidates = new[]
        {
            Candidate(20, "Álex", "Sørensen", "Álex", PersonTraits.Real),
            Candidate(21, "Åsa", "Öberg", "Åsa", PersonTraits.Real),
            Candidate(22, "若林", "蓮", string.Empty, PersonTraits.Real),
        };

        var accented = PersonSearchQuery.Search(candidates, "áLEX");
        var swedish = PersonSearchQuery.Search(candidates, "öBERG");
        var japanese = PersonSearchQuery.Search(candidates, "若林");

        Assert.Equal(new[] { 20 }, accented.Results.Select(result => result.Uid));
        Assert.Equal(new PersonIdentity(20, "Álex", "Sørensen", "Álex"), accented.Results[0].Person.Identity);
        Assert.Equal(new[] { 21 }, swedish.Results.Select(result => result.Uid));
        Assert.Equal(new PersonIdentity(21, "Åsa", "Öberg", "Åsa"), swedish.Results[0].Person.Identity);
        Assert.Equal(new[] { 22 }, japanese.Results.Select(result => result.Uid));
        Assert.Equal(new PersonIdentity(22, "若林", "蓮", string.Empty), japanese.Results[0].Person.Identity);
    }

    [Fact]
    public void Search_FullNameQuery_MatchesAcrossFirstAndSecondNames()
    {
        var candidates = new[]
        {
            Candidate(20, "Álex", "Sørensen", "Álex", PersonTraits.Real),
        };

        var outcome = PersonSearchQuery.Search(candidates, "álex sørensen");

        Assert.Equal(new[] { 20 }, outcome.Results.Select(result => result.Uid));
    }

    [Fact]
    public void Search_SameNamePeople_RemainDistinctByUid()
    {
        var candidates = new[]
        {
            Candidate(30, "Álex", "Sørensen", "Álex", PersonTraits.Real),
            Candidate(31, "Álex", "Sørensen", "Álex", PersonTraits.Real),
        };

        var outcome = PersonSearchQuery.Search(candidates, "álex");

        Assert.Equal(new[] { 30, 31 }, outcome.Results.Select(result => result.Uid));
        Assert.NotEqual(outcome.Results[0].Person.Identity.Uid, outcome.Results[1].Person.Identity.Uid);
    }

    [Fact]
    public void Search_NoMatch_ReturnsEmptyResultsWhileKeepingExcludedReasons()
    {
        var candidates = new[]
        {
            Candidate(40, "Mia", "O'Neil", "Mia", PersonTraits.Real),
            Candidate(41, "Genny", "Generated", string.Empty, new PersonTraits(true, false, false, false)),
        };

        var outcome = PersonSearchQuery.Search(candidates, "no such person");

        Assert.Empty(outcome.Results);
        Assert.Single(outcome.Excluded);
        Assert.Equal(41, outcome.Excluded[0].Uid);
    }

    [Fact]
    public void Search_RoleContext_UsesMostRecentHistoryEntry()
    {
        var playing = new PersonHistory(
            new[] { new PlayingHistoryEntry(2025, "Synthetic Athletic", "Fictional Premier", 21, 4) },
            new[] { new NonPlayingHistoryEntry(2024, "Coach", "Old Club") });
        var staff = new PersonHistory(
            Array.Empty<PlayingHistoryEntry>(),
            new[] { new NonPlayingHistoryEntry(2026, "Head of Youth", "Synthetic Athletic") });
        var empty = PersonHistory.Empty;
        var candidates = new[]
        {
            new PersonCandidate(50, new PersonRecord(new PersonIdentity(50, "A", "One", string.Empty), playing, PersonTraits.Real), null),
            new PersonCandidate(51, new PersonRecord(new PersonIdentity(51, "B", "Two", string.Empty), staff, PersonTraits.Real), null),
            new PersonCandidate(52, new PersonRecord(new PersonIdentity(52, "C", "Three", string.Empty), empty, PersonTraits.Real), null),
        };

        var outcome = PersonSearchQuery.Search(candidates, string.Empty);

        Assert.Contains("Player", outcome.Results[0].RoleContext, StringComparison.Ordinal);
        Assert.Contains("Synthetic Athletic", outcome.Results[0].RoleContext, StringComparison.Ordinal);
        Assert.Contains("Head of Youth", outcome.Results[1].RoleContext, StringComparison.Ordinal);
        Assert.Contains("2026", outcome.Results[1].RoleContext, StringComparison.Ordinal);
        Assert.Equal("No history recorded", outcome.Results[2].RoleContext);
    }

    [Fact]
    public void Search_LargeCandidateSet_CompletesWithinTwoSeconds()
    {
        var candidates = new List<PersonCandidate>(20000);
        for (var index = 0; index < 19999; index++)
        {
            candidates.Add(Candidate(10000 + index, "Person", $"Number {index}", string.Empty, PersonTraits.Real));
        }

        candidates.Add(Candidate(999999, "Étoile", "Target", string.Empty, PersonTraits.Real));
        var stopwatch = Stopwatch.StartNew();

        var outcome = PersonSearchQuery.Search(candidates, "étoile");

        stopwatch.Stop();
        Assert.Single(outcome.Results);
        Assert.Equal(999999, outcome.Results[0].Uid);
        Assert.True(
            stopwatch.Elapsed < TimeSpan.FromSeconds(2),
            $"Search took {stopwatch.Elapsed.TotalMilliseconds:F0} ms.");
    }

    private static PersonCandidate Candidate(
        int uid,
        string firstName,
        string secondName,
        string commonName,
        PersonTraits traits) =>
        PersonCandidate.Readable(new PersonRecord(
            new PersonIdentity(uid, firstName, secondName, commonName),
            PersonHistory.Empty,
            traits));
}
