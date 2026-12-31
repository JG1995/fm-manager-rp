using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class PersonSearchQueryTests
{
    [Fact]
    public void Evaluate_KeepsFmOrderAndExcludesIneligibleAndUnreadablePeopleWithReasons()
    {
        var candidates = new[]
        {
            Readable(15, "Zoë Real", "Real", new PersonTraits(false, false, false, true)),
            Readable(11, "Genny Generated", "Generated", new PersonTraits(true, false, false, false)),
            Readable(12, "Neo Newgen", "Newgen", new PersonTraits(false, true, false, false)),
            Readable(13, "Hugo Manager", "Manager", new PersonTraits(false, false, true, false)),
            PersonCandidate.Unreadable(14, "Person 14 did not answer 'Name'."),
            Readable(10, "Álex Sørensen", "Sørensen"),
            Readable(16, "Neymar", "Neymar"),
        };

        var outcome = PersonSearchQuery.Evaluate(candidates, truncated: false);

        Assert.Equal(new[] { 15, 10 }, outcome.Results.Select(result => result.Uid));
        Assert.Equal(
            new[]
            {
                new ExcludedPerson(11, "Generated people cannot be selected.", Unreadable: false),
                new ExcludedPerson(12, "Newgens cannot be selected.", Unreadable: false),
                new ExcludedPerson(13, "Human-managed people cannot be selected.", Unreadable: false),
                new ExcludedPerson(14, "Person 14 did not answer 'Name'.", Unreadable: true),
                new ExcludedPerson(
                    16,
                    "FM supplies only a single name for this person, so the first and second name cannot be filled.",
                    Unreadable: false),
            },
            outcome.Excluded);
        Assert.False(outcome.Truncated);
    }

    [Fact]
    public void Evaluate_ReportsWhetherFmCutTheResultsShort()
    {
        var candidates = new[] { Readable(10, "Álex Sørensen", "Sørensen") };

        Assert.True(PersonSearchQuery.Evaluate(candidates, truncated: true).Truncated);
        Assert.False(PersonSearchQuery.Evaluate(candidates, truncated: false).Truncated);
    }

    [Fact]
    public void Evaluate_DuplicateUid_KeepsTheFirstOccurrenceOnly()
    {
        var candidates = new[]
        {
            Readable(10, "Álex Sørensen", "Sørensen"),
            Readable(10, "Álex Sørensen", "Sørensen"),
            PersonCandidate.Unreadable(20, "Person 20 did not answer 'Surname'."),
            Readable(20, "Mia O'Neil", "O'Neil"),
            PersonCandidate.Unreadable(10, "Person 10 did not answer 'Name'."),
        };

        var outcome = PersonSearchQuery.Evaluate(candidates, truncated: false);

        Assert.Equal(new[] { 10 }, outcome.Results.Select(result => result.Uid));
        Assert.Equal(new[] { new ExcludedPerson(20, "Person 20 did not answer 'Surname'.", Unreadable: true) }, outcome.Excluded);
    }

    [Fact]
    public void Evaluate_PeopleWhoseIdCouldNotBeRead_AreEachExcluded()
    {
        var candidates = new[]
        {
            PersonCandidate.Unreadable(0, "The first row did not answer 'UniqueId'."),
            PersonCandidate.Unreadable(0, "The second row did not answer 'UniqueId'."),
            PersonCandidate.Unreadable(0, " "),
        };

        var outcome = PersonSearchQuery.Evaluate(candidates, truncated: false);

        Assert.Empty(outcome.Results);
        Assert.Equal(
            new[]
            {
                new ExcludedPerson(0, "The first row did not answer 'UniqueId'.", Unreadable: true),
                new ExcludedPerson(0, "The second row did not answer 'UniqueId'.", Unreadable: true),
                new ExcludedPerson(0, "The person's data is unreadable.", Unreadable: true),
            },
            outcome.Excluded);
    }

    [Fact]
    public void Evaluate_MalformedCandidates_AreExcludedInsteadOfThrowing()
    {
        var candidates = new PersonCandidate?[]
        {
            null,
            PersonCandidate.Readable(new PersonSummary(null!, PersonTraits.Real, null)),
            new PersonCandidate(60, null, null),
            new PersonCandidate(61, TestPeople.Summary(62, "Mia O'Neil", "O'Neil"), null),
        };

        var outcome = PersonSearchQuery.Evaluate(candidates!, truncated: false);

        Assert.Empty(outcome.Results);
        Assert.Equal(
            new[]
            {
                new ExcludedPerson(0, "The person identifier is invalid.", Unreadable: false),
                new ExcludedPerson(60, "The person's data is unreadable.", Unreadable: true),
                new ExcludedPerson(61, "The person record does not match the selected UID.", Unreadable: false),
            },
            outcome.Excluded);
    }

    [Fact]
    public void Evaluate_SameNamePeople_RemainDistinctRowsSelectedByUid()
    {
        var candidates = new[]
        {
            Readable(30, "Álex Sørensen", "Sørensen", details: new PersonDetails(Job: "Player", Club: "Synthetic Athletic")),
            Readable(31, "Álex Sørensen", "Sørensen", details: new PersonDetails(Job: "Scout", Club: "Fictional United")),
        };

        var outcome = PersonSearchQuery.Evaluate(candidates, truncated: false);

        Assert.Equal(new[] { 30, 31 }, outcome.Results.Select(result => result.Uid));
        Assert.Equal(outcome.Results[0].DisplayName, outcome.Results[1].DisplayName);
        Assert.Equal(30, outcome.Results[0].Person.Identity.Uid);
        Assert.Equal(31, outcome.Results[1].Person.Identity.Uid);
        Assert.NotEqual(outcome.Results[0].RoleContext, outcome.Results[1].RoleContext);
    }

    [Fact]
    public void Evaluate_DisplayNameAndRowKeepUnicodeExactlyAsSupplied()
    {
        var details = new PersonDetails(Nationality: "Česko", Job: "Trenér", Club: "Fútbol Ñandú");
        var candidates = new[]
        {
            Readable(22, "若林 蓮", "蓮", details: details, recordHint: 4821),
            Readable(23, "Jose\u0301 Mu\u0308ller", "Mu\u0308ller"),
        };

        var outcome = PersonSearchQuery.Evaluate(candidates, truncated: false);

        Assert.Equal("若林 蓮", outcome.Results[0].DisplayName);
        Assert.Equal("Trenér · Fútbol Ñandú", outcome.Results[0].RoleContext);
        Assert.Equal(TestPeople.Summary(22, "若林 蓮", "蓮", details: details, recordHint: 4821), outcome.Results[0].Person);
        Assert.Equal("Jose\u0301 Mu\u0308ller", outcome.Results[1].DisplayName);
    }

    [Theory]
    [InlineData("Head of Youth", "Synthetic Athletic", false, "Head of Youth · Synthetic Athletic")]
    [InlineData("Player", null, false, "Player")]
    [InlineData(" ", "Synthetic Athletic", false, "Synthetic Athletic")]
    [InlineData(null, null, false, "No current role")]
    [InlineData("Coach", "Synthetic Athletic", true, "Coach · Synthetic Athletic · Retired")]
    [InlineData("Player", "", true, "Player · Retired")]
    [InlineData(null, null, true, "No current role · Retired")]
    public void DescribeRole_CombinesJobClubAndRetirement(string? job, string? club, bool retired, string expected)
    {
        var details = new PersonDetails(Job: job, Club: club);
        var traits = new PersonTraits(false, false, false, retired);

        Assert.Equal(expected, PersonSearchQuery.DescribeRole(details, traits));
    }

    [Fact]
    public void DescribeRole_WithoutDetailsOrTraits_ReportsNoCurrentRole()
    {
        Assert.Equal("No current role", PersonSearchQuery.DescribeRole(null, null));
        Assert.Equal("No current role · Retired", PersonSearchQuery.DescribeRole(null, new PersonTraits(false, false, false, true)));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("  \t ", "")]
    [InlineData("  Sørensen ", "Sørensen")]
    [InlineData("Álex  Sørensen", "Álex  Sørensen")]
    public void NormalizeQuery_TrimsTheTextAndNothingElse(string? text, string expected)
    {
        Assert.Equal(expected, PersonSearchQuery.NormalizeQuery(text));
    }

    [Fact]
    public void MinimumQueryLength_IsTwoCharacters()
    {
        Assert.Equal(2, PersonSearchQuery.MinimumQueryLength);
    }

    [Fact]
    public void Evaluate_NullCandidates_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => PersonSearchQuery.Evaluate(null!, truncated: false));
    }

    [Fact]
    public void Evaluate_FewThousandCandidates_CompletesWellUnderASecond()
    {
        var candidates = new List<PersonCandidate>(5000);
        for (var index = 0; index < 5000; index++)
        {
            var number = index.ToString(CultureInfo.InvariantCulture);
            candidates.Add(index % 7 == 0
                ? PersonCandidate.Unreadable(10000 + index, "Person did not answer 'Name'.")
                : Readable(
                    10000 + index,
                    "Person Number " + number,
                    "Number " + number,
                    details: new PersonDetails(Job: "Player", Club: "Club " + number)));
        }

        PersonSearchQuery.Evaluate(candidates, truncated: true);
        var stopwatch = Stopwatch.StartNew();

        var outcome = PersonSearchQuery.Evaluate(candidates, truncated: true);

        stopwatch.Stop();
        Assert.Equal(5000, outcome.Results.Count + outcome.Excluded.Count);
        Assert.True(
            stopwatch.Elapsed < TimeSpan.FromMilliseconds(500),
            $"Evaluating 5,000 candidates took {stopwatch.Elapsed.TotalMilliseconds:F0} ms.");
    }

    private static PersonCandidate Readable(
        int uid,
        string name,
        string surname,
        PersonTraits? traits = null,
        PersonDetails? details = null,
        int? recordHint = null) =>
        PersonCandidate.Readable(TestPeople.Summary(uid, name, surname, traits, details, recordHint));
}
