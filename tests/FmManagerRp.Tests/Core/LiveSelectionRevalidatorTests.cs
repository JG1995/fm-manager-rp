using System;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class LiveSelectionRevalidatorTests
{
    private static readonly PersonRecord Selected = TestPeople.Record(
        1001,
        "Álex Sørensen",
        "Sørensen",
        new PersonHistory(
            new[] { new PlayingHistoryEntry("2025/26", "Synthetic Athletic", "Fictional Premier", 20, 5) },
            Array.Empty<NonPlayingHistoryEntry>()),
        details: new PersonDetails(Job: "Player", Club: "Synthetic Athletic"),
        recordHint: 11);

    [Fact]
    public void Revalidate_SamePersonLive_ReturnsTheLiveRecord()
    {
        var live = Selected with
        {
            Traits = new PersonTraits(false, false, false, true),
            Details = new PersonDetails(Job: "Coach", Club: "Fictional United"),
            RecordHint = 4711,
        };

        var validation = LiveSelectionRevalidator.Revalidate(Selected, live, null);

        Assert.True(validation.Succeeded);
        Assert.Same(live, validation.Person);
        Assert.Null(validation.Error);
    }

    [Fact]
    public void Revalidate_PersonNoLongerResolves_IsRejectedWithTheReadError()
    {
        var withError = LiveSelectionRevalidator.Revalidate(Selected, null, "Person 1001 is not in this career.");
        var withoutError = LiveSelectionRevalidator.Revalidate(Selected, null, null);

        Assert.False(withError.Succeeded);
        Assert.Null(withError.Person);
        Assert.Equal(
            "The selected person no longer resolves in the live new-career source: Person 1001 is not in this career.",
            withError.Error);
        Assert.False(withoutError.Succeeded);
        Assert.Equal("The selected person no longer resolves in the live new-career source.", withoutError.Error);
    }

    [Fact]
    public void Revalidate_PersonNoLongerEligible_IsRejectedWithTheEligibilityReason()
    {
        var humanManaged = Selected with { Traits = new PersonTraits(false, false, true, false) };
        var unreadHistory = Selected with { History = null };

        Assert.Equal(
            "Human-managed people cannot be selected.",
            LiveSelectionRevalidator.Revalidate(Selected, humanManaged, null).Error);
        Assert.Equal(
            "The person's history is unreadable.",
            LiveSelectionRevalidator.Revalidate(Selected, unreadHistory, null).Error);
    }

    [Fact]
    public void Revalidate_IdentityOrHistoryChanged_IsRejected()
    {
        const string changed = "The selected person changed in the live new-career source. Review the selection again.";
        var renamed = Selected with { Identity = Selected.Identity with { Name = "Alex Sørensen" } };
        var otherPerson = Selected with { Identity = Selected.Identity with { Uid = 1008 } };
        var otherHistory = Selected with { History = PersonHistory.Empty };

        Assert.Equal(changed, LiveSelectionRevalidator.Revalidate(Selected, renamed, null).Error);
        Assert.Equal(changed, LiveSelectionRevalidator.Revalidate(Selected, otherPerson, null).Error);
        Assert.Equal(changed, LiveSelectionRevalidator.Revalidate(Selected, otherHistory, null).Error);
    }
}
