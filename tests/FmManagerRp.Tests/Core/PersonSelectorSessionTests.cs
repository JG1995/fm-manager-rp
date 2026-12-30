using System;
using System.Linq;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class PersonSelectorSessionTests
{
    [Fact]
    public void Constructor_BlankSearch_EntersBrowseStateWithEligibleResults()
    {
        var session = new PersonSelectorSession(Candidates());

        var snapshot = session.Snapshot;

        Assert.Equal(SelectorMode.Browse, snapshot.Mode);
        Assert.Equal(string.Empty, snapshot.SearchText);
        Assert.Equal(new[] { 1001, 1002, 1003, 1007, 1008, 1011 }, snapshot.Results.Select(result => result.Uid));
        Assert.Equal(SelectorFocus.SearchInput, snapshot.Focus);
        Assert.Null(snapshot.Preview);
        Assert.Null(snapshot.Error);
        Assert.Equal(5, snapshot.Excluded.Count);
    }

    [Fact]
    public void SetSearchText_NonMatching_EntersNoResultsDistinctFromBlankBrowse()
    {
        var session = new PersonSelectorSession(Candidates());

        session.SetSearchText("no such person");

        var noResults = session.Snapshot;
        Assert.Equal(SelectorMode.NoResults, noResults.Mode);
        Assert.Empty(noResults.Results);
        Assert.False(string.IsNullOrWhiteSpace(noResults.Message));
        Assert.Null(noResults.Error);

        session.SetSearchText("   \t");

        var browse = session.Snapshot;
        Assert.Equal(SelectorMode.Browse, browse.Mode);
        Assert.Equal("   \t", browse.SearchText);
        Assert.Null(browse.Error);
    }

    [Fact]
    public void SetSearchText_Matching_EntersResultsModeAndResetsFocus()
    {
        var session = new PersonSelectorSession(Candidates());

        session.SetSearchText("Álex");

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.Results, snapshot.Mode);
        Assert.Equal(new[] { 1001, 1008 }, snapshot.Results.Select(result => result.Uid));
        Assert.Equal(0, snapshot.FocusedResultIndex);
        Assert.Equal(SelectorFocus.SearchInput, snapshot.Focus);
    }

    [Fact]
    public void Preview_EmptyHistory_ExposesExplicitEmptyFlagsAndIsNotAnError()
    {
        var session = new PersonSelectorSession(Candidates());
        session.SetSearchText("Mia");

        session.Execute(SelectorCommand.Activate);

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.Preview, snapshot.Mode);
        Assert.Null(snapshot.Error);
        Assert.NotNull(snapshot.Preview);
        Assert.True(snapshot.Preview!.PlayingHistoryIsEmpty);
        Assert.True(snapshot.Preview.NonPlayingHistoryIsEmpty);
        Assert.Empty(snapshot.Preview.History.Playing);
        Assert.Empty(snapshot.Preview.History.NonPlaying);
        Assert.Contains(snapshot.Excluded, item => item.Uid == 1004);
    }

    [Fact]
    public void Preview_NonEmptyHistoryAndUnicode_PreservesExactValues()
    {
        var session = new PersonSelectorSession(Candidates());
        session.SetSearchText("若林");

        session.Execute(SelectorCommand.Activate);

        var preview = session.Snapshot.Preview!;
        Assert.Equal(new PersonIdentity(1003, "若林", "蓮", string.Empty), preview.Identity);
        Assert.True(preview.PlayingHistoryIsEmpty);
        Assert.False(preview.NonPlayingHistoryIsEmpty);
        Assert.Equal(
            new[] { new NonPlayingHistoryEntry(2025, "Head of Youth", "Synthetic Athletic") },
            preview.History.NonPlaying);
        Assert.Equal("若林 蓮", preview.DisplayName);
        Assert.Contains("Head of Youth", preview.RoleContext, StringComparison.Ordinal);
    }

    [Fact]
    public void ActivatePreviewAndConfirm_ReturnsSelectedPersonByUid()
    {
        var session = new PersonSelectorSession(Candidates());
        session.SetSearchText("Álex");
        session.Execute(SelectorCommand.SelectNextResult);

        session.Execute(SelectorCommand.Activate);
        var preview = session.Snapshot.Preview!;
        session.Execute(SelectorCommand.Activate);

        var outcome = session.Outcome!;
        Assert.True(outcome.Closed);
        Assert.True(outcome.Confirmed);
        Assert.NotNull(outcome.SelectedPerson);
        Assert.Equal(1008, preview.Uid);
        Assert.Equal(1008, outcome.SelectedPerson!.Identity.Uid);
        Assert.Equal(new PersonIdentity(1008, "Álex", "Sørensen", "Álex"), outcome.SelectedPerson.Identity);
    }

    [Fact]
    public void Cancel_ClosesCancelledWithoutSelectedPerson()
    {
        var session = new PersonSelectorSession(Candidates());
        session.SetSearchText("Álex");
        session.Execute(SelectorCommand.Activate);

        session.Execute(SelectorCommand.Cancel);

        var outcome = session.Outcome!;
        Assert.True(outcome.Closed);
        Assert.False(outcome.Confirmed);
        Assert.Null(outcome.SelectedPerson);
    }

    [Fact]
    public void FocusNavigation_CyclesAllowedControlsPerMode()
    {
        var session = new PersonSelectorSession(Candidates());

        session.Execute(SelectorCommand.FocusNext);
        Assert.Equal(SelectorFocus.ResultsList, session.Snapshot.Focus);
        session.Execute(SelectorCommand.FocusNext);
        Assert.Equal(SelectorFocus.CancelAction, session.Snapshot.Focus);
        session.Execute(SelectorCommand.FocusNext);
        Assert.Equal(SelectorFocus.SearchInput, session.Snapshot.Focus);
        session.Execute(SelectorCommand.FocusPrevious);
        Assert.Equal(SelectorFocus.CancelAction, session.Snapshot.Focus);

        session.SetSearchText("Álex");
        session.Execute(SelectorCommand.Activate);
        Assert.Equal(SelectorFocus.PreviewConfirm, session.Snapshot.Focus);
        session.Execute(SelectorCommand.FocusNext);
        Assert.Equal(SelectorFocus.PreviewBack, session.Snapshot.Focus);
        session.Execute(SelectorCommand.FocusNext);
        Assert.Equal(SelectorFocus.PreviewConfirm, session.Snapshot.Focus);
    }

    [Fact]
    public void FocusNavigation_WithoutResults_SkipsResultsList()
    {
        var session = new PersonSelectorSession(Candidates());
        session.SetSearchText("no such person");

        session.Execute(SelectorCommand.FocusNext);

        Assert.Equal(SelectorFocus.CancelAction, session.Snapshot.Focus);
        session.Execute(SelectorCommand.FocusNext);
        Assert.Equal(SelectorFocus.SearchInput, session.Snapshot.Focus);
    }

    [Fact]
    public void ResultNavigation_ClampsAtBoundariesAndIgnoresPreview()
    {
        var session = new PersonSelectorSession(Candidates());
        session.SetSearchText("Álex");

        session.Execute(SelectorCommand.SelectNextResult);
        session.Execute(SelectorCommand.SelectNextResult);
        Assert.Equal(1, session.Snapshot.FocusedResultIndex);
        session.Execute(SelectorCommand.SelectPreviousResult);
        Assert.Equal(0, session.Snapshot.FocusedResultIndex);
        session.Execute(SelectorCommand.SelectPreviousResult);
        Assert.Equal(0, session.Snapshot.FocusedResultIndex);

        session.Execute(SelectorCommand.Activate);
        session.Execute(SelectorCommand.SelectNextResult);
        Assert.Equal(0, session.Snapshot.FocusedResultIndex);
    }

    [Fact]
    public void Back_FromPreview_ReturnsToResultsAndClearsPreview()
    {
        var session = new PersonSelectorSession(Candidates());
        session.SetSearchText("Álex");
        session.Execute(SelectorCommand.Activate);

        session.Execute(SelectorCommand.Back);

        Assert.Equal(SelectorMode.Results, session.Snapshot.Mode);
        Assert.Null(session.Snapshot.Preview);
        Assert.Equal(SelectorFocus.ResultsList, session.Snapshot.Focus);
    }

    [Fact]
    public void RejectConfirmation_KeepsPreviewOpenWithErrorUntilNextCommand()
    {
        var session = new PersonSelectorSession(Candidates());
        session.SetSearchText("Álex");
        session.Execute(SelectorCommand.Activate);

        session.RejectConfirmation("The selected person is no longer live.");

        Assert.Null(session.Outcome);
        Assert.Equal(SelectorMode.Preview, session.Snapshot.Mode);
        Assert.Contains("no longer live", session.Snapshot.Error, StringComparison.Ordinal);
        session.Execute(SelectorCommand.Back);
        Assert.Null(session.Snapshot.Error);
    }

    [Fact]
    public void UnavailableSource_ReportsErrorAndOffersCancelOnly()
    {
        var session = new PersonSelectorSession(Array.Empty<PersonCandidate>(), "The live person source is unavailable.");

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.Unavailable, snapshot.Mode);
        Assert.Empty(snapshot.Results);
        Assert.Contains("unavailable", snapshot.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(SelectorFocus.CancelAction, snapshot.Focus);

        session.Execute(SelectorCommand.FocusNext);
        Assert.Equal(SelectorFocus.CancelAction, session.Snapshot.Focus);
        session.Execute(SelectorCommand.Activate);
        Assert.True(session.Outcome!.Closed);
        Assert.False(session.Outcome.Confirmed);
    }

    [Fact]
    public void RejectConfirmation_OutsidePreview_IsIgnored()
    {
        var session = new PersonSelectorSession(Candidates());

        session.RejectConfirmation("ignored");

        Assert.Null(session.Snapshot.Error);
        Assert.Null(session.Outcome);
    }

    private static PersonCandidate[] Candidates() =>
    (
        new[]
        {
            Candidate(1001, "Álex", "Sørensen", "Álex", PersonTraits.Real, PlayingEntry("Synthetic Athletic")),
            Candidate(1002, "Mia", "O'Neil", "Mia", PersonTraits.Real, PersonHistory.Empty),
            Candidate(1003, "若林", "蓮", string.Empty, PersonTraits.Real, new PersonHistory(
                Array.Empty<PlayingHistoryEntry>(),
                new[] { new NonPlayingHistoryEntry(2025, "Head of Youth", "Synthetic Athletic") })),
            Candidate(1004, "Genny", "Generated", "Genny", new PersonTraits(true, false, false, false), PersonHistory.Empty),
            Candidate(1005, "Neo", "Newgen", "Neo", new PersonTraits(false, true, false, false), PersonHistory.Empty),
            Candidate(1006, "Hugo", "Manager", "Hugo", new PersonTraits(false, false, true, false), PersonHistory.Empty),
            Candidate(1007, "Retired", "Real", "Retired Real", new PersonTraits(false, false, false, true), PlayingEntry("Fútbol Ñandú")),
            Candidate(1008, "Álex", "Sørensen", "Álex", PersonTraits.Real, new PersonHistory(
                Array.Empty<PlayingHistoryEntry>(),
                new[] { new NonPlayingHistoryEntry(2023, "Scout", "Fictional United") })),
            PersonCandidate.Unreadable(1009, "Person 1009 member 'SecondName' is missing."),
            PersonCandidate.Unreadable(1010, "Person 1010 member 'PlayingHistory' is missing."),
            Candidate(1011, "Åsa", "Öberg", "Åsa", PersonTraits.Real, PersonHistory.Empty),
        })
        .OrderBy(candidate => candidate.Uid)
        .ToArray();

    private static PersonHistory PlayingEntry(string club) => new(
        new[] { new PlayingHistoryEntry(2025, club, "Fictional Premier", 20, 5) },
        Array.Empty<NonPlayingHistoryEntry>());

    private static PersonCandidate Candidate(
        int uid,
        string firstName,
        string secondName,
        string commonName,
        PersonTraits traits,
        PersonHistory history) =>
        PersonCandidate.Readable(new PersonRecord(
            new PersonIdentity(uid, firstName, secondName, commonName),
            history,
            traits));
}
