using System;
using System.Collections.Generic;
using System.Linq;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class PersonSelectorSessionTests
{
    private const string BrowseHint = "Type at least two letters of a name to search the people in this career.";
    private const string NoResults = "No eligible real people match this search.";

    private static readonly PersonRecord Alex = TestPeople.Record(
        1001,
        "Álex Sørensen",
        "Sørensen",
        new PersonHistory(
            new[] { new PlayingHistoryEntry("2025/26", "Synthetic Athletic", "Fictional Premier", 20, 5) },
            Array.Empty<NonPlayingHistoryEntry>()),
        details: new PersonDetails(Job: "Player", Club: "Synthetic Athletic"),
        recordHint: 11);

    private static readonly PersonRecord Mia = TestPeople.Record(1002, "Mia O'Neil", "O'Neil", recordHint: 12);

    private static readonly PersonRecord Ren = TestPeople.Record(
        1003,
        "若林 蓮",
        "蓮",
        new PersonHistory(
            Array.Empty<PlayingHistoryEntry>(),
            new[] { new NonPlayingHistoryEntry("2025 -", "Head of Youth", "Fútbol Ñandú") }),
        details: new PersonDetails(Nationality: "日本", Job: "Head of Youth", Club: "Fútbol Ñandú"),
        recordHint: 13);

    private static readonly PersonRecord OtherAlex = TestPeople.Record(
        1008,
        "Álex Sørensen",
        "Sørensen",
        new PersonHistory(
            Array.Empty<PlayingHistoryEntry>(),
            new[] { new NonPlayingHistoryEntry("2023 -", "Scout", "Fictional United") }),
        details: new PersonDetails(Job: "Scout", Club: "Fictional United"),
        recordHint: 18);

    [Fact]
    public void NewSession_IsBlankBrowseWithHintAndNothingToRead()
    {
        var session = new PersonSelectorSession();

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.Browse, snapshot.Mode);
        Assert.Equal(string.Empty, snapshot.SearchText);
        Assert.Empty(snapshot.Results);
        Assert.False(snapshot.HasResults);
        Assert.Equal(0, snapshot.FocusedResultIndex);
        Assert.Equal(SelectorFocus.SearchInput, snapshot.Focus);
        Assert.Null(snapshot.Preview);
        Assert.Equal(BrowseHint, snapshot.Message);
        Assert.Null(snapshot.Error);
        Assert.Empty(snapshot.Excluded);
        Assert.False(snapshot.IsBusy);
        Assert.False(snapshot.Truncated);
        Assert.Null(session.TakeRequest());
        Assert.Null(session.Outcome);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t")]
    [InlineData("a")]
    [InlineData("  a ")]
    public void SetSearchText_BlankOrTooShort_ShowsTheHintWithoutSearchingOrError(string? text)
    {
        var session = SessionWithResults(Alex);

        session.SetSearchText(text);

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.Browse, snapshot.Mode);
        Assert.Equal(text ?? string.Empty, snapshot.SearchText);
        Assert.Empty(snapshot.Results);
        Assert.Equal(BrowseHint, snapshot.Message);
        Assert.Null(snapshot.Error);
        Assert.False(snapshot.IsBusy);
        Assert.Null(session.TakeRequest());
    }

    [Fact]
    public void SetSearchText_LongEnough_AsksForASearchOfTheTrimmedText()
    {
        var session = new PersonSelectorSession();

        session.SetSearchText("  Sørensen ");

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.Searching, snapshot.Mode);
        Assert.True(snapshot.IsBusy);
        Assert.Equal("  Sørensen ", snapshot.SearchText);
        Assert.Empty(snapshot.Results);
        Assert.Equal("Searching…", snapshot.Message);
        Assert.Null(snapshot.Error);
        var request = Assert.IsType<SearchRequest>(session.TakeRequest());
        Assert.Equal("Sørensen", request.Query);
        Assert.Null(session.TakeRequest());
    }

    [Fact]
    public void CompleteSearch_WithEligiblePeople_ShowsThemInFmOrder()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("sø");
        var request = session.TakeRequest()!;
        var outcome = PersonSearchQuery.Evaluate(
            new[]
            {
                PersonCandidate.Readable(TestPeople.SummaryOf(OtherAlex)),
                PersonCandidate.Unreadable(1009, "Person 1009 did not answer 'Surname'."),
                PersonCandidate.Readable(TestPeople.SummaryOf(Alex)),
            },
            truncated: false);

        session.CompleteSearch(request.Id, outcome);

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.Results, snapshot.Mode);
        Assert.Equal(new[] { 1008, 1001 }, snapshot.Results.Select(result => result.Uid));
        Assert.True(snapshot.HasResults);
        Assert.Equal(0, snapshot.FocusedResultIndex);
        Assert.Equal(SelectorFocus.SearchInput, snapshot.Focus);
        Assert.False(snapshot.IsBusy);
        Assert.False(snapshot.Truncated);
        Assert.Equal("1 more matched but cannot be selected: Person 1009 did not answer 'Surname'.", snapshot.Message);
        Assert.Null(snapshot.Error);
        Assert.Equal(
            new[] { new ExcludedPerson(1009, "Person 1009 did not answer 'Surname'.", Unreadable: true) },
            snapshot.Excluded);
        Assert.Null(session.TakeRequest());
    }

    [Fact]
    public void CompleteSearch_WithOnlyEligiblePeople_SaysNothingBesidesTheRows()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("sø");

        session.CompleteSearch(session.TakeRequest()!.Id, Found(false, Alex, OtherAlex));

        Assert.Equal(SelectorMode.Results, session.Snapshot.Mode);
        Assert.Null(session.Snapshot.Message);
    }

    [Fact]
    public void CompleteSearch_WhenEveryPersonFmFoundIsUnreadable_IsASearchFailure_NotNoResults()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("sø");
        var request = session.TakeRequest()!;

        session.CompleteSearch(
            request.Id,
            PersonSearchQuery.Evaluate(
                new[]
                {
                    PersonCandidate.Unreadable(1009, "Person 1009 did not answer 'Surname'."),
                    PersonCandidate.Unreadable(0, "FM's people list holds an item that is not a search result."),
                },
                truncated: false));

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.SearchFailed, snapshot.Mode);
        Assert.Equal(
            "FM found people for this search, but they could not be read: Person 1009 did not answer 'Surname'.",
            snapshot.Error);
        Assert.Null(snapshot.Message);
        Assert.Empty(snapshot.Results);
        Assert.False(snapshot.IsBusy);

        // As after any failed search, the same text can be tried again and typing on starts over.
        session.Execute(SelectorCommand.Activate);
        Assert.Equal(SelectorMode.Searching, session.Snapshot.Mode);
        Assert.Null(session.Snapshot.Error);
    }

    [Fact]
    public void CompleteSearch_WithoutResults_OneUnreadablePersonAmongIneligibleOnes_IsStillASearchFailure()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("ge");
        var request = session.TakeRequest()!;
        var generated = TestPeople.Summary(1004, "Genny Generated", "Generated", new PersonTraits(true, false, false, false));

        session.CompleteSearch(
            request.Id,
            PersonSearchQuery.Evaluate(
                new[]
                {
                    PersonCandidate.Readable(generated),
                    PersonCandidate.Unreadable(1009, "Person 1009 did not answer 'Surname'."),
                },
                truncated: false));

        Assert.Equal(SelectorMode.SearchFailed, session.Snapshot.Mode);
        Assert.Equal(
            "FM found people for this search, but they could not be read: Person 1009 did not answer 'Surname'.",
            session.Snapshot.Error);
    }

    [Fact]
    public void CompleteSearch_WhenEveryPersonFmFoundIsIneligible_IsNoResults_AndSaysWhyTheyCannotBeSelected()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("ge");
        var request = session.TakeRequest()!;
        var generated = new PersonTraits(true, false, false, false);
        var newgen = new PersonTraits(false, true, false, false);

        session.CompleteSearch(
            request.Id,
            PersonSearchQuery.Evaluate(
                new[]
                {
                    PersonCandidate.Readable(TestPeople.Summary(1004, "Genny Generated", "Generated", generated)),
                    PersonCandidate.Readable(TestPeople.Summary(1005, "Neo Newgen", "Newgen", newgen)),
                    PersonCandidate.Readable(TestPeople.Summary(1006, "Gina Generated", "Generated", generated)),
                },
                truncated: false));

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.NoResults, snapshot.Mode);
        Assert.Null(snapshot.Error);
        Assert.Equal(
            NoResults + " 3 more matched but cannot be selected: Generated people cannot be selected; Newgens cannot be selected.",
            snapshot.Message);
    }

    [Fact]
    public void CompleteSearch_TruncatedWithExclusions_SaysBoth()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("sø");
        var request = session.TakeRequest()!;

        session.CompleteSearch(
            request.Id,
            PersonSearchQuery.Evaluate(
                new[]
                {
                    PersonCandidate.Readable(TestPeople.SummaryOf(Alex)),
                    PersonCandidate.Readable(TestPeople.Summary(1004, "Genny Generated", "Generated", new PersonTraits(true, false, false, false))),
                    PersonCandidate.Readable(TestPeople.SummaryOf(OtherAlex)),
                },
                truncated: true));

        Assert.Equal(
            "Showing the first 2 matches. Refine the search to narrow them. "
            + "1 more matched but cannot be selected: Generated people cannot be selected.",
            session.Snapshot.Message);
    }

    [Fact]
    public void CompleteSearch_WithoutEligiblePeople_IsNoResultsAndNotAnError()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("no such person");
        var request = session.TakeRequest()!;

        session.CompleteSearch(request.Id, Found());

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.NoResults, snapshot.Mode);
        Assert.Empty(snapshot.Results);
        Assert.Equal(NoResults, snapshot.Message);
        Assert.Null(snapshot.Error);
        Assert.False(snapshot.IsBusy);
        Assert.Equal("no such person", snapshot.SearchText);
    }

    [Fact]
    public void CompleteSearch_Truncated_SaysHowManyMatchesAreShown()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("sø");
        var request = session.TakeRequest()!;

        session.CompleteSearch(request.Id, Found(truncated: true, Alex, OtherAlex));

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.Results, snapshot.Mode);
        Assert.True(snapshot.Truncated);
        Assert.Equal("Showing the first 2 matches. Refine the search to narrow them.", snapshot.Message);
        Assert.Null(snapshot.Error);
    }

    [Fact]
    public void CompleteSearch_TruncatedWithoutEligiblePeople_DoesNotClaimThatNothingMatches()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("ge");
        var request = session.TakeRequest()!;
        var generated = TestPeople.Summary(1004, "Genny Generated", "Generated", new PersonTraits(true, false, false, false));

        session.CompleteSearch(
            request.Id,
            PersonSearchQuery.Evaluate(new[] { PersonCandidate.Readable(generated) }, truncated: true));

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.NoResults, snapshot.Mode);
        Assert.True(snapshot.Truncated);
        Assert.Equal(
            "None of the first matches is an eligible real person. Refine the search to narrow them. "
            + "1 more matched but cannot be selected: Generated people cannot be selected.",
            snapshot.Message);
        Assert.Null(snapshot.Error);
    }

    [Fact]
    public void FailSearch_IsAVisibleErrorAndTheUserCanKeepTyping()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("sø");
        var request = session.TakeRequest()!;

        session.FailSearch(request.Id, "FM did not answer the people search.");

        var failed = session.Snapshot;
        Assert.Equal(SelectorMode.SearchFailed, failed.Mode);
        Assert.Equal("FM did not answer the people search.", failed.Error);
        Assert.Null(failed.Message);
        Assert.Empty(failed.Results);
        Assert.False(failed.IsBusy);
        Assert.Equal(SelectorFocus.SearchInput, failed.Focus);
        Assert.Null(session.TakeRequest());

        session.SetSearchText("sør");

        Assert.Equal(SelectorMode.Searching, session.Snapshot.Mode);
        Assert.Null(session.Snapshot.Error);
        Assert.Equal("sør", Assert.IsType<SearchRequest>(session.TakeRequest()).Query);
    }

    [Fact]
    public void FailSearch_WithoutErrorText_StillReportsAnError()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("sø");

        session.FailSearch(session.TakeRequest()!.Id, " ");

        Assert.Equal(SelectorMode.SearchFailed, session.Snapshot.Mode);
        Assert.False(string.IsNullOrWhiteSpace(session.Snapshot.Error));
    }

    [Fact]
    public void SearchFailed_KeepsItsErrorWhileFocusMovesAndRetriesFromTheSearchInput()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("sø");
        session.FailSearch(session.TakeRequest()!.Id, "FM did not answer the people search.");

        session.Execute(SelectorCommand.FocusNext);
        Assert.Equal(SelectorFocus.CancelAction, session.Snapshot.Focus);
        session.Execute(SelectorCommand.SelectNextResult);
        session.Execute(SelectorCommand.FocusNext);
        Assert.Equal(SelectorFocus.SearchInput, session.Snapshot.Focus);
        Assert.Equal(SelectorMode.SearchFailed, session.Snapshot.Mode);
        Assert.Equal("FM did not answer the people search.", session.Snapshot.Error);

        session.Execute(SelectorCommand.Activate);

        Assert.Equal(SelectorMode.Searching, session.Snapshot.Mode);
        Assert.Null(session.Snapshot.Error);
        Assert.Equal("sø", Assert.IsType<SearchRequest>(session.TakeRequest()).Query);
    }

    [Fact]
    public void BlankNoResultSearchErrorAndEmptyHistoryStates_AreEachDistinguishable()
    {
        var blank = new PersonSelectorSession().Snapshot;

        var noResultSession = new PersonSelectorSession();
        noResultSession.SetSearchText("zz");
        noResultSession.CompleteSearch(noResultSession.TakeRequest()!.Id, Found());
        var noResult = noResultSession.Snapshot;

        var errorSession = new PersonSelectorSession();
        errorSession.SetSearchText("zz");
        errorSession.FailSearch(errorSession.TakeRequest()!.Id, "FM did not answer the people search.");
        var searchError = errorSession.Snapshot;

        var emptyHistory = SessionInPreview(Mia).Snapshot;

        var modes = new[] { blank.Mode, noResult.Mode, searchError.Mode, emptyHistory.Mode };
        Assert.Equal(modes.Length, modes.Distinct().Count());
        Assert.Null(blank.Error);
        Assert.Null(noResult.Error);
        Assert.NotNull(searchError.Error);
        Assert.Null(emptyHistory.Error);
        Assert.NotEqual(blank.Message, noResult.Message);
        Assert.True(emptyHistory.Preview!.PlayingHistoryIsEmpty);
        Assert.True(emptyHistory.Preview.NonPlayingHistoryIsEmpty);
    }

    [Fact]
    public void Message_SaysWhatTheSelectorWaitsFor_AndWhatConfirmingDoes()
    {
        var messages = SessionsInEveryState().ToDictionary(state => state.State, state => state.Session.Snapshot.Message);

        Assert.Equal("Searching…", messages["Searching"]);
        Assert.Equal("Reading the selected person…", messages["LoadingPreview"]);
        Assert.Equal("Confirm to fill manager creation from this person.", messages["Preview"]);
        Assert.Equal("Checking the selected person…", messages["Confirming"]);

        // Where an error says everything, nothing is added to it.
        Assert.Null(messages["SearchFailed"]);
        Assert.Null(messages["Unavailable"]);
    }

    [Fact]
    public void Message_WhileAPreviewLoads_TakesThePlaceOfWhatWasSaidAboutTheResults_UntilTheyAreBack()
    {
        const string AboutTheResults = "Showing the first 1 matches. Refine the search to narrow them.";
        var session = new PersonSelectorSession();
        session.SetSearchText("search");
        session.CompleteSearch(session.TakeRequest()!.Id, Found(true, Alex));
        Assert.Equal(AboutTheResults, session.Snapshot.Message);

        session.Execute(SelectorCommand.Activate);
        Assert.Equal("Reading the selected person…", session.Snapshot.Message);

        session.FailPreview(session.TakeRequest()!.Id, "FM did not answer.");
        Assert.Equal(AboutTheResults, session.Snapshot.Message);
    }

    [Fact]
    public void SetSearchText_WithTheQueryThatIsBeingSearched_StartsNoNewRequest_AndKeepsOnlyTheText()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("sø");
        var request = session.TakeRequest()!;

        // A trailing space is no other search.
        session.SetSearchText("sø ");

        Assert.Equal("sø ", session.Snapshot.SearchText);
        Assert.Equal(SelectorMode.Searching, session.Snapshot.Mode);
        Assert.Null(session.TakeRequest());

        session.CompleteSearch(request.Id, Found(false, Alex));
        Assert.Equal(SelectorMode.Results, session.Snapshot.Mode);
        Assert.Equal(new[] { 1001 }, session.Snapshot.Results.Select(result => result.Uid));
    }

    [Fact]
    public void SetSearchText_WithTheQueryWhoseResultsAreShown_ChangesNothingButTheText()
    {
        var session = SessionWithResults(Alex, Mia);
        session.Execute(SelectorCommand.FocusNext);
        session.Execute(SelectorCommand.SelectNextResult);
        var before = session.Snapshot;

        session.SetSearchText(" search ");

        Assert.Equal(before with { SearchText = " search " }, session.Snapshot);
        Assert.Same(before.Results, session.Snapshot.Results);
        Assert.Equal(SelectorFocus.ResultsList, session.Snapshot.Focus);
        Assert.Equal(1, session.Snapshot.FocusedResultIndex);
        Assert.Null(session.TakeRequest());
    }

    [Fact]
    public void SetSearchText_WithTheQueryThatFoundNobody_ChangesNothingButTheText()
    {
        var session = SessionWithResults();

        session.SetSearchText("search ");

        Assert.Equal(SelectorMode.NoResults, session.Snapshot.Mode);
        Assert.Null(session.TakeRequest());
    }

    [Fact]
    public void SetSearchText_WithTheQueryWhoseSearchFailed_KeepsTheError_AndTheRetryCommandStillAsksAgain()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("sø");
        session.FailSearch(session.TakeRequest()!.Id, "FM did not answer the people search.");

        session.SetSearchText("sø ");

        Assert.Equal(SelectorMode.SearchFailed, session.Snapshot.Mode);
        Assert.Equal("FM did not answer the people search.", session.Snapshot.Error);
        Assert.Null(session.TakeRequest());

        session.Execute(SelectorCommand.Activate);

        Assert.Equal(SelectorMode.Searching, session.Snapshot.Mode);
        Assert.Equal("sø", Assert.IsType<SearchRequest>(session.TakeRequest()).Query);
    }

    [Fact]
    public void SetSearchText_WithTheSameQuery_WhileAPreviewLoads_LeavesThePreviewLoading()
    {
        var session = SessionWithResults(Alex);
        session.Execute(SelectorCommand.Activate);
        var request = session.TakeRequest()!;

        session.SetSearchText("search ");

        Assert.Equal(SelectorMode.LoadingPreview, session.Snapshot.Mode);
        session.CompletePreview(request.Id, Alex);
        Assert.Equal(SelectorMode.Preview, session.Snapshot.Mode);
    }

    [Fact]
    public void SetSearchText_WithAnotherQueryThanTheOneShown_SearchesAgain_AlsoAfterItWasTooShort()
    {
        var session = SessionWithResults(Alex);

        session.SetSearchText("s");
        Assert.Equal(SelectorMode.Browse, session.Snapshot.Mode);
        session.SetSearchText("search");

        Assert.Equal(SelectorMode.Searching, session.Snapshot.Mode);
        Assert.Equal("search", Assert.IsType<SearchRequest>(session.TakeRequest()).Query);
    }

    [Fact]
    public void StaleSearchAnswers_AreIgnoredOnceTheUserTypedOn()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("sø");
        var first = session.TakeRequest()!;
        session.SetSearchText("sør");
        var second = session.TakeRequest()!;
        Assert.NotEqual(first.Id, second.Id);

        session.CompleteSearch(first.Id, Found(false, Mia));
        Assert.Equal(SelectorMode.Searching, session.Snapshot.Mode);
        Assert.Empty(session.Snapshot.Results);

        session.FailSearch(first.Id, "Too late.");
        Assert.Equal(SelectorMode.Searching, session.Snapshot.Mode);
        Assert.Null(session.Snapshot.Error);

        session.CompleteSearch(second.Id, Found(false, Alex));
        Assert.Equal(SelectorMode.Results, session.Snapshot.Mode);
        Assert.Equal(new[] { 1001 }, session.Snapshot.Results.Select(result => result.Uid));

        session.CompleteSearch(second.Id, Found(false, Mia));
        Assert.Equal(new[] { 1001 }, session.Snapshot.Results.Select(result => result.Uid));
    }

    [Fact]
    public void NewerRequest_ReplacesAnOlderOneThatWasNeverTaken()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("sø");
        session.SetSearchText("sør");

        var request = Assert.IsType<SearchRequest>(session.TakeRequest());

        Assert.Equal("sør", request.Query);
        Assert.Null(session.TakeRequest());
    }

    [Fact]
    public void ShorteningTheTextWhileSearching_ReturnsToBrowseAndDropsTheSearch()
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("sø");
        var taken = session.TakeRequest()!;
        session.SetSearchText("sør");

        session.SetSearchText("s");

        Assert.Equal(SelectorMode.Browse, session.Snapshot.Mode);
        Assert.False(session.Snapshot.IsBusy);
        Assert.Null(session.TakeRequest());
        session.CompleteSearch(taken.Id, Found(false, Alex));
        Assert.Equal(SelectorMode.Browse, session.Snapshot.Mode);
        Assert.Empty(session.Snapshot.Results);
    }

    [Fact]
    public void Activate_OnAResult_AsksForThePreviewOfTheFocusedRow()
    {
        var session = SessionWithResults(Alex, OtherAlex);
        session.Execute(SelectorCommand.SelectNextResult);

        session.Execute(SelectorCommand.Activate);

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.LoadingPreview, snapshot.Mode);
        Assert.True(snapshot.IsBusy);
        Assert.Null(snapshot.Preview);
        Assert.Equal(1, snapshot.FocusedResultIndex);
        var request = Assert.IsType<PreviewRequest>(session.TakeRequest());
        Assert.Equal(TestPeople.SummaryOf(OtherAlex), request.Person);
        Assert.Equal(18, request.Person.RecordHint);
    }

    [Fact]
    public void CompletePreview_ShowsIdentityRoleAndBothHistories()
    {
        var session = SessionWithResults(Alex, OtherAlex);
        session.Execute(SelectorCommand.Activate);
        var request = session.TakeRequest()!;

        session.CompletePreview(request.Id, Alex);

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.Preview, snapshot.Mode);
        Assert.False(snapshot.IsBusy);
        Assert.Null(snapshot.Error);
        Assert.Equal(SelectorFocus.PreviewConfirm, snapshot.Focus);
        var preview = snapshot.Preview!;
        Assert.Same(Alex, preview.Person);
        Assert.Equal("Álex Sørensen", preview.DisplayName);
        Assert.Equal("Player · Synthetic Athletic", preview.RoleContext);
        Assert.False(preview.PlayingHistoryIsEmpty);
        Assert.True(preview.NonPlayingHistoryIsEmpty);
        Assert.Equal(new[] { 1001, 1008 }, snapshot.Results.Select(result => result.Uid));
    }

    [Fact]
    public void CompletePreview_PersonWithoutAnyHistory_IsAValidPreviewWithExplicitEmptySections()
    {
        var snapshot = SessionInPreview(Mia).Snapshot;

        Assert.Equal(SelectorMode.Preview, snapshot.Mode);
        Assert.Null(snapshot.Error);
        Assert.True(snapshot.Preview!.PlayingHistoryIsEmpty);
        Assert.True(snapshot.Preview.NonPlayingHistoryIsEmpty);
        Assert.Empty(snapshot.Preview.Person.History!.Playing);
        Assert.Empty(snapshot.Preview.Person.History.NonPlaying);
        Assert.Equal("No current role", snapshot.Preview.RoleContext);
        Assert.Equal("No playing history is recorded for this person.", PersonPreview.EmptyPlayingHistoryMessage);
        Assert.Equal("No non-playing history is recorded for this person.", PersonPreview.EmptyNonPlayingHistoryMessage);
    }

    [Fact]
    public void CompletePreview_UnicodeIdentityAndHistory_ArePreservedExactly()
    {
        var preview = SessionInPreview(Ren).Snapshot.Preview!;

        Assert.Equal(new PersonIdentity(1003, "若林 蓮", "蓮"), preview.Person.Identity);
        Assert.Equal("若林 蓮", preview.DisplayName);
        Assert.Equal("Head of Youth · Fútbol Ñandú", preview.RoleContext);
        Assert.Equal("日本", preview.Person.Details!.Nationality);
        Assert.True(preview.PlayingHistoryIsEmpty);
        Assert.False(preview.NonPlayingHistoryIsEmpty);
        Assert.Equal(
            new[] { new NonPlayingHistoryEntry("2025 -", "Head of Youth", "Fútbol Ñandú") },
            preview.Person.History!.NonPlaying);
    }

    [Fact]
    public void CompletePreview_PersonWhoseHistoryCouldNotBeRead_ReturnsToResultsWithTheReason()
    {
        var session = SessionWithResults(Alex, Mia);
        session.Execute(SelectorCommand.Activate);
        var request = session.TakeRequest()!;

        session.CompletePreview(request.Id, Alex with { History = null });

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.Results, snapshot.Mode);
        Assert.Equal("The person's history is unreadable.", snapshot.Error);
        Assert.Null(snapshot.Preview);
        Assert.False(snapshot.IsBusy);
        Assert.Equal(SelectorFocus.ResultsList, snapshot.Focus);
        Assert.Equal(new[] { 1001, 1002 }, snapshot.Results.Select(result => result.Uid));
    }

    [Fact]
    public void CompletePreview_PersonWhoIsNoLongerEligible_ReturnsToResultsWithTheReason()
    {
        var session = SessionWithResults(Alex);
        session.Execute(SelectorCommand.Activate);
        var request = session.TakeRequest()!;

        session.CompletePreview(request.Id, Alex with { Traits = new PersonTraits(false, false, true, false) });

        Assert.Equal(SelectorMode.Results, session.Snapshot.Mode);
        Assert.Equal("Human-managed people cannot be selected.", session.Snapshot.Error);
        Assert.Null(session.Snapshot.Preview);
    }

    [Fact]
    public void CompletePreview_AnotherPersonThanTheSelectedRow_ReturnsToResultsWithAnError()
    {
        var session = SessionWithResults(Alex, OtherAlex);
        session.Execute(SelectorCommand.Activate);
        var request = session.TakeRequest()!;

        session.CompletePreview(request.Id, OtherAlex);

        Assert.Equal(SelectorMode.Results, session.Snapshot.Mode);
        Assert.Equal("The person that was read is not the selected person.", session.Snapshot.Error);
        Assert.Null(session.Snapshot.Preview);
    }

    [Fact]
    public void FailPreview_ReturnsToResultsWithTheErrorUntilTheNextCommand()
    {
        var session = SessionWithResults(Alex, Mia);
        session.Execute(SelectorCommand.Activate);
        var request = session.TakeRequest()!;

        session.FailPreview(request.Id, "Person 1001 did not answer 'CareerStatsPerSeason'.");

        Assert.Equal(SelectorMode.Results, session.Snapshot.Mode);
        Assert.Equal("Person 1001 did not answer 'CareerStatsPerSeason'.", session.Snapshot.Error);
        Assert.False(session.Snapshot.IsBusy);
        Assert.Null(session.TakeRequest());

        session.Execute(SelectorCommand.SelectNextResult);

        Assert.Null(session.Snapshot.Error);
        Assert.Equal(1, session.Snapshot.FocusedResultIndex);
    }

    [Fact]
    public void StalePreviewAnswer_IsIgnoredOnceTheUserTypedOn()
    {
        var session = SessionWithResults(Alex);
        session.Execute(SelectorCommand.Activate);
        var previewRequest = session.TakeRequest()!;
        session.SetSearchText("mia");
        var searchRequest = session.TakeRequest()!;

        session.CompletePreview(previewRequest.Id, Alex);
        session.FailPreview(previewRequest.Id, "Too late.");
        session.CompletePreview(searchRequest.Id, Alex);

        Assert.Equal(SelectorMode.Searching, session.Snapshot.Mode);
        Assert.Null(session.Snapshot.Preview);
        Assert.Null(session.Snapshot.Error);
    }

    [Theory]
    [InlineData(SelectorCommand.Confirm)]
    [InlineData(SelectorCommand.Activate)]
    public void ConfirmOrActivateOnTheConfirmControl_AsksForLiveConfirmationOfThePreviewedPerson(SelectorCommand command)
    {
        var session = SessionInPreview(Alex);

        session.Execute(command);

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.Confirming, snapshot.Mode);
        Assert.True(snapshot.IsBusy);
        Assert.Same(Alex, snapshot.Preview!.Person);
        Assert.Null(session.Outcome);
        var request = Assert.IsType<ConfirmRequest>(session.TakeRequest());
        Assert.Same(Alex, request.Previewed);
    }

    [Fact]
    public void CompleteConfirmation_SamePersonLive_ClosesConfirmedWithTheLiveRecord()
    {
        var session = SessionInPreview(Alex);
        session.Execute(SelectorCommand.Confirm);
        var request = session.TakeRequest()!;
        var live = Alex with
        {
            Details = new PersonDetails(Job: "Player", Club: "Fictional United"),
            RecordHint = 4711,
        };

        session.CompleteConfirmation(request.Id, live);

        var outcome = session.Outcome!;
        Assert.True(outcome.Closed);
        Assert.True(outcome.Confirmed);
        Assert.Same(live, outcome.SelectedPerson);
        Assert.Null(session.TakeRequest());
    }

    [Fact]
    public void CompleteConfirmation_PersonChangedLive_StaysInPreviewWithAnError()
    {
        var session = SessionInPreview(Alex);
        session.Execute(SelectorCommand.Confirm);
        var request = session.TakeRequest()!;

        session.CompleteConfirmation(request.Id, Alex with { Identity = Alex.Identity with { Name = "Álex Sorensen", Surname = "Sorensen" } });

        Assert.Null(session.Outcome);
        Assert.Equal(SelectorMode.Preview, session.Snapshot.Mode);
        Assert.False(session.Snapshot.IsBusy);
        Assert.Equal(
            "The selected person changed in the live new-career source. Review the selection again.",
            session.Snapshot.Error);
        Assert.Same(Alex, session.Snapshot.Preview!.Person);
    }

    [Fact]
    public void CompleteConfirmation_PersonNoLongerEligibleLive_StaysInPreviewWithTheReason()
    {
        var session = SessionInPreview(Alex);
        session.Execute(SelectorCommand.Confirm);
        var request = session.TakeRequest()!;

        session.CompleteConfirmation(request.Id, Alex with { Traits = new PersonTraits(false, false, true, false) });

        Assert.Null(session.Outcome);
        Assert.Equal(SelectorMode.Preview, session.Snapshot.Mode);
        Assert.Equal("Human-managed people cannot be selected.", session.Snapshot.Error);
    }

    [Fact]
    public void RejectConfirmation_StaysInPreviewWithTheErrorUntilTheNextCommand()
    {
        var session = SessionInPreview(Alex);
        session.Execute(SelectorCommand.Confirm);
        var request = session.TakeRequest()!;

        session.RejectConfirmation(request.Id, "Person 1001 no longer resolves in this career.");

        Assert.Null(session.Outcome);
        Assert.Equal(SelectorMode.Preview, session.Snapshot.Mode);
        Assert.False(session.Snapshot.IsBusy);
        Assert.Equal("Person 1001 no longer resolves in this career.", session.Snapshot.Error);
        Assert.Equal(SelectorFocus.PreviewConfirm, session.Snapshot.Focus);

        session.Execute(SelectorCommand.FocusNext);

        Assert.Null(session.Snapshot.Error);
        Assert.Equal(SelectorMode.Preview, session.Snapshot.Mode);
    }

    [Fact]
    public void RejectConfirmation_ThenConfirmAgain_AsksAgainWithANewRequest()
    {
        var session = SessionInPreview(Alex);
        session.Execute(SelectorCommand.Confirm);
        var first = session.TakeRequest()!;
        session.RejectConfirmation(first.Id, "FM did not answer.");

        session.Execute(SelectorCommand.Confirm);

        var second = Assert.IsType<ConfirmRequest>(session.TakeRequest());
        Assert.NotEqual(first.Id, second.Id);
        session.CompleteConfirmation(first.Id, Alex);
        Assert.Null(session.Outcome);
        session.CompleteConfirmation(second.Id, Alex);
        Assert.True(session.Outcome!.Confirmed);
    }

    [Fact]
    public void ConfirmationAnswers_AreIgnoredUnlessTheyAnswerTheActiveConfirmation()
    {
        var session = SessionInPreview(Alex);

        session.CompleteConfirmation(1, Alex);
        session.RejectConfirmation(1, "Not asked.");

        Assert.Null(session.Outcome);
        Assert.Equal(SelectorMode.Preview, session.Snapshot.Mode);
        Assert.Null(session.Snapshot.Error);

        session.Execute(SelectorCommand.Confirm);
        var request = session.TakeRequest()!;
        session.CompletePreview(request.Id, Alex);
        session.CompleteSearch(request.Id, Found(false, Mia));

        Assert.Equal(SelectorMode.Confirming, session.Snapshot.Mode);
        Assert.Null(session.Outcome);
    }

    [Fact]
    public void Back_FromPreview_ReturnsToTheResults()
    {
        var session = SessionInPreview(Alex, Alex, Mia);

        session.Execute(SelectorCommand.Back);

        Assert.Equal(SelectorMode.Results, session.Snapshot.Mode);
        Assert.Null(session.Snapshot.Preview);
        Assert.Equal(SelectorFocus.ResultsList, session.Snapshot.Focus);
        Assert.Equal(new[] { 1001, 1002 }, session.Snapshot.Results.Select(result => result.Uid));
        Assert.Null(session.TakeRequest());
    }

    [Fact]
    public void Activate_OnTheBackControl_ReturnsToTheResults()
    {
        var session = SessionInPreview(Alex);
        session.Execute(SelectorCommand.FocusNext);
        Assert.Equal(SelectorFocus.PreviewBack, session.Snapshot.Focus);

        session.Execute(SelectorCommand.Activate);

        Assert.Equal(SelectorMode.Results, session.Snapshot.Mode);
        Assert.Null(session.Outcome);
    }

    [Fact]
    public void Back_OutsidePreview_DoesNothing()
    {
        var session = SessionWithResults(Alex);
        var before = session.Snapshot;

        session.Execute(SelectorCommand.Back);
        session.Execute(SelectorCommand.Confirm);

        Assert.Equal(before, session.Snapshot);
        Assert.Null(session.Outcome);
    }

    [Fact]
    public void Cancel_ClosesCancelledFromEveryState()
    {
        foreach (var (state, session) in SessionsInEveryState())
        {
            session.Execute(SelectorCommand.Cancel);

            var outcome = session.Outcome;
            Assert.True(outcome is not null, state);
            Assert.True(outcome!.Closed, state);
            Assert.False(outcome.Confirmed, state);
            Assert.Null(outcome.SelectedPerson);
            Assert.Null(session.TakeRequest());
        }
    }

    [Fact]
    public void Cancel_WhileConfirming_IgnoresTheLateAnswer()
    {
        var session = SessionInPreview(Alex);
        session.Execute(SelectorCommand.Confirm);
        var request = session.TakeRequest()!;

        session.Execute(SelectorCommand.Cancel);
        session.CompleteConfirmation(request.Id, Alex);

        Assert.False(session.Outcome!.Confirmed);
        Assert.Null(session.Outcome.SelectedPerson);
    }

    [Fact]
    public void WhileBusy_NavigationIsIgnored()
    {
        var navigation = new[]
        {
            SelectorCommand.FocusNext,
            SelectorCommand.FocusPrevious,
            SelectorCommand.SelectNextResult,
            SelectorCommand.SelectPreviousResult,
            SelectorCommand.Activate,
            SelectorCommand.Back,
            SelectorCommand.Confirm,
        };

        foreach (var (state, session) in SessionsInEveryState().Where(entry => entry.Session.Snapshot.IsBusy))
        {
            var before = session.Snapshot;
            session.TakeRequest();

            foreach (var command in navigation)
            {
                session.Execute(command);
            }

            Assert.True(before == session.Snapshot, state);
            Assert.Null(session.Outcome);
            Assert.Null(session.TakeRequest());
        }
    }

    [Fact]
    public void TypingWhileAPreviewLoadsOrConfirms_StartsANewSearch()
    {
        var loading = SessionWithResults(Alex);
        loading.Execute(SelectorCommand.Activate);
        var confirming = SessionInPreview(Alex);
        confirming.Execute(SelectorCommand.Confirm);
        var confirmRequest = confirming.TakeRequest()!;

        loading.SetSearchText("mia");
        confirming.SetSearchText("mia");
        confirming.CompleteConfirmation(confirmRequest.Id, Alex);

        Assert.Equal(SelectorMode.Searching, loading.Snapshot.Mode);
        Assert.Equal("mia", Assert.IsType<SearchRequest>(loading.TakeRequest()).Query);
        Assert.Equal(SelectorMode.Searching, confirming.Snapshot.Mode);
        Assert.Null(confirming.Snapshot.Preview);
        Assert.Null(confirming.Outcome);
    }

    [Fact]
    public void FocusNavigation_CyclesTheTargetsValidForTheMode()
    {
        var browse = new PersonSelectorSession();
        AssertFocusCycle(browse, SelectorFocus.SearchInput, SelectorFocus.CancelAction);

        var results = SessionWithResults(Alex, Mia);
        AssertFocusCycle(results, SelectorFocus.SearchInput, SelectorFocus.ResultsList, SelectorFocus.CancelAction);

        var noResults = SessionWithResults();
        Assert.Equal(SelectorMode.NoResults, noResults.Snapshot.Mode);
        AssertFocusCycle(noResults, SelectorFocus.SearchInput, SelectorFocus.CancelAction);

        var preview = SessionInPreview(Alex);
        AssertFocusCycle(preview, SelectorFocus.PreviewConfirm, SelectorFocus.PreviewBack);
    }

    [Fact]
    public void ResultNavigation_MovesWithinTheResultsAndClampsAtTheEnds()
    {
        var session = SessionWithResults(Alex, Mia, Ren);

        session.Execute(SelectorCommand.SelectPreviousResult);
        Assert.Equal(0, session.Snapshot.FocusedResultIndex);
        session.Execute(SelectorCommand.SelectNextResult);
        session.Execute(SelectorCommand.SelectNextResult);
        session.Execute(SelectorCommand.SelectNextResult);
        Assert.Equal(2, session.Snapshot.FocusedResultIndex);
        session.Execute(SelectorCommand.SelectPreviousResult);
        Assert.Equal(1, session.Snapshot.FocusedResultIndex);

        session.Execute(SelectorCommand.FocusNext);
        session.Execute(SelectorCommand.FocusNext);
        Assert.Equal(SelectorFocus.CancelAction, session.Snapshot.Focus);
        session.Execute(SelectorCommand.SelectNextResult);
        Assert.Equal(1, session.Snapshot.FocusedResultIndex);
    }

    [Fact]
    public void ResultNavigation_InPreview_DoesNotMoveTheSelection()
    {
        var session = SessionInPreview(Alex, Alex, Mia);

        session.Execute(SelectorCommand.SelectNextResult);

        Assert.Equal(0, session.Snapshot.FocusedResultIndex);
        Assert.Equal(SelectorMode.Preview, session.Snapshot.Mode);
    }

    [Fact]
    public void Activate_OnTheCancelControl_ClosesCancelled()
    {
        var session = SessionWithResults(Alex);
        session.Execute(SelectorCommand.FocusPrevious);
        Assert.Equal(SelectorFocus.CancelAction, session.Snapshot.Focus);

        session.Execute(SelectorCommand.Activate);

        Assert.True(session.Outcome!.Closed);
        Assert.False(session.Outcome.Confirmed);
        Assert.Null(session.TakeRequest());
    }

    [Fact]
    public void Activate_InTheSearchInputWithoutResults_DoesNothing()
    {
        var blank = new PersonSelectorSession();
        var noResults = SessionWithResults();

        blank.Execute(SelectorCommand.Activate);
        noResults.Execute(SelectorCommand.Activate);

        Assert.Equal(SelectorMode.Browse, blank.Snapshot.Mode);
        Assert.Null(blank.TakeRequest());
        Assert.Equal(SelectorMode.NoResults, noResults.Snapshot.Mode);
        Assert.Null(noResults.TakeRequest());
    }

    [Fact]
    public void UnavailableSession_ReportsItsErrorAndOffersCancelOnly()
    {
        var session = new PersonSelectorSession("FM build 27.3.0 is not supported.");

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.Unavailable, snapshot.Mode);
        Assert.Equal("FM build 27.3.0 is not supported.", snapshot.Error);
        Assert.Null(snapshot.Message);
        Assert.Empty(snapshot.Results);
        Assert.False(snapshot.IsBusy);
        Assert.Equal(SelectorFocus.CancelAction, snapshot.Focus);

        session.SetSearchText("sørensen");
        session.Execute(SelectorCommand.FocusNext);
        session.Execute(SelectorCommand.SelectNextResult);
        session.Execute(SelectorCommand.Confirm);
        session.Execute(SelectorCommand.Back);

        Assert.Equal(SelectorMode.Unavailable, session.Snapshot.Mode);
        Assert.Equal(SelectorFocus.CancelAction, session.Snapshot.Focus);
        Assert.Equal("FM build 27.3.0 is not supported.", session.Snapshot.Error);
        Assert.Null(session.TakeRequest());
        Assert.Null(session.Outcome);

        session.Execute(SelectorCommand.Activate);

        Assert.True(session.Outcome!.Closed);
        Assert.False(session.Outcome.Confirmed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void SessionWithoutSourceError_IsAvailable(string? sourceError)
    {
        Assert.Equal(SelectorMode.Browse, new PersonSelectorSession(sourceError).Snapshot.Mode);
    }

    [Fact]
    public void ClosedSession_IgnoresFurtherInputAndAnswers()
    {
        var session = SessionWithResults(Alex);
        session.Execute(SelectorCommand.Cancel);
        var closed = session.Snapshot;

        session.SetSearchText("mia");
        session.Execute(SelectorCommand.Activate);
        session.CompleteSearch(1, Found(false, Mia));

        Assert.Equal(closed, session.Snapshot);
        Assert.Null(session.TakeRequest());
        Assert.False(session.Outcome!.Confirmed);
    }

    [Fact]
    public void UnknownCommand_Throws()
    {
        var session = new PersonSelectorSession();

        Assert.Throws<ArgumentOutOfRangeException>(() => session.Execute((SelectorCommand)99));
    }

    private static PersonSearchOutcome Found(bool truncated = false, params PersonRecord[] people) =>
        PersonSearchQuery.Evaluate(
            people.Select(person => PersonCandidate.Readable(TestPeople.SummaryOf(person))).ToArray(),
            truncated);

    private static PersonSelectorSession SessionWithResults(params PersonRecord[] people)
    {
        var session = new PersonSelectorSession();
        session.SetSearchText("search");
        session.CompleteSearch(session.TakeRequest()!.Id, Found(false, people));
        return session;
    }

    /// <summary>Opens the preview of <paramref name="person"/>, found alone unless <paramref name="results"/> lists the rows.</summary>
    private static PersonSelectorSession SessionInPreview(PersonRecord person, params PersonRecord[] results)
    {
        var rows = results.Length == 0 ? new[] { person } : results;
        var session = SessionWithResults(rows);
        for (var index = 0; index < Array.IndexOf(rows, person); index++)
        {
            session.Execute(SelectorCommand.SelectNextResult);
        }

        session.Execute(SelectorCommand.Activate);
        session.CompletePreview(session.TakeRequest()!.Id, person);
        Assert.Equal(SelectorMode.Preview, session.Snapshot.Mode);
        return session;
    }

    private static IEnumerable<(string State, PersonSelectorSession Session)> SessionsInEveryState()
    {
        yield return ("Browse", new PersonSelectorSession());

        var searching = new PersonSelectorSession();
        searching.SetSearchText("search");
        yield return ("Searching", searching);

        yield return ("Results", SessionWithResults(Alex, Mia));
        yield return ("NoResults", SessionWithResults());

        var searchFailed = new PersonSelectorSession();
        searchFailed.SetSearchText("search");
        searchFailed.FailSearch(searchFailed.TakeRequest()!.Id, "FM did not answer the people search.");
        yield return ("SearchFailed", searchFailed);

        var loadingPreview = SessionWithResults(Alex, Mia);
        loadingPreview.Execute(SelectorCommand.Activate);
        yield return ("LoadingPreview", loadingPreview);

        yield return ("Preview", SessionInPreview(Alex));

        var confirming = SessionInPreview(Alex);
        confirming.Execute(SelectorCommand.Confirm);
        yield return ("Confirming", confirming);

        yield return ("Unavailable", new PersonSelectorSession("FM build 27.3.0 is not supported."));
    }

    private static void AssertFocusCycle(PersonSelectorSession session, params SelectorFocus[] order)
    {
        Assert.Equal(order[0], session.Snapshot.Focus);
        foreach (var expected in order.Skip(1).Append(order[0]))
        {
            session.Execute(SelectorCommand.FocusNext);
            Assert.Equal(expected, session.Snapshot.Focus);
        }

        foreach (var expected in order.Reverse())
        {
            session.Execute(SelectorCommand.FocusPrevious);
            Assert.Equal(expected, session.Snapshot.Focus);
        }
    }

    [Fact]
    public void ActivateResult_OnAShownRow_HighlightsItAndAsksForItsPreview()
    {
        var session = SessionWithResults(Alex, Mia, OtherAlex);

        session.ActivateResult(2);

        var snapshot = session.Snapshot;
        Assert.Equal(SelectorMode.LoadingPreview, snapshot.Mode);
        Assert.True(snapshot.IsBusy);
        Assert.Equal(2, snapshot.FocusedResultIndex);
        Assert.Equal(SelectorFocus.ResultsList, snapshot.Focus);
        var request = Assert.IsType<PreviewRequest>(session.TakeRequest());
        Assert.Equal(TestPeople.SummaryOf(OtherAlex), request.Person);
        Assert.Null(session.TakeRequest());
    }

    [Fact]
    public void ActivateResult_WhileTheCancelControlHasFocus_PreviewsTheRowInsteadOfCancelling()
    {
        var session = SessionWithResults(Alex, Mia);
        session.Execute(SelectorCommand.FocusPrevious);
        Assert.Equal(SelectorFocus.CancelAction, session.Snapshot.Focus);

        session.ActivateResult(1);

        Assert.Null(session.Outcome);
        Assert.Equal(SelectorMode.LoadingPreview, session.Snapshot.Mode);
        Assert.Equal(1, session.Snapshot.FocusedResultIndex);
        var request = Assert.IsType<PreviewRequest>(session.TakeRequest());
        session.CompletePreview(request.Id, Mia);
        Assert.Equal(SelectorMode.Preview, session.Snapshot.Mode);
        Assert.Equal(Mia, session.Snapshot.Preview!.Person);
    }

    [Fact]
    public void ActivateResult_ClearsTheErrorOfTheEarlierInput()
    {
        var session = SessionWithResults(Alex, Mia);
        session.Execute(SelectorCommand.Activate);
        session.FailPreview(session.TakeRequest()!.Id, "Person 1001 did not answer 'CareerStatsPerSeason'.");
        Assert.NotNull(session.Snapshot.Error);

        session.ActivateResult(1);

        Assert.Null(session.Snapshot.Error);
        Assert.Equal(SelectorMode.LoadingPreview, session.Snapshot.Mode);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    [InlineData(int.MaxValue)]
    public void ActivateResult_WithAnIndexThatIsNotShown_IsIgnored(int index)
    {
        var session = SessionWithResults(Alex, Mia);
        var before = session.Snapshot;

        session.ActivateResult(index);

        Assert.Equal(before, session.Snapshot);
        Assert.Null(session.TakeRequest());
        Assert.Null(session.Outcome);
    }

    [Fact]
    public void ActivateResult_OutsideTheResultsOrWhileBusy_IsIgnored()
    {
        foreach (var (state, session) in SessionsInEveryState().Where(entry => entry.State != "Results"))
        {
            var awaited = session.TakeRequest();
            var before = session.Snapshot;

            session.ActivateResult(0);

            Assert.True(before == session.Snapshot, state);
            Assert.True(session.TakeRequest() is null, state);
            Assert.True(session.Outcome is null, state);
            if (awaited is PreviewRequest preview)
            {
                // The preview that was already loading is still the one that is answered.
                session.CompletePreview(preview.Id, Alex);
                Assert.Equal(SelectorMode.Preview, session.Snapshot.Mode);
            }
        }
    }

    [Fact]
    public void ActivateResult_OnAClosedSession_IsIgnored()
    {
        var session = SessionWithResults(Alex);
        session.Execute(SelectorCommand.Cancel);
        var closed = session.Snapshot;

        session.ActivateResult(0);

        Assert.Equal(closed, session.Snapshot);
        Assert.Null(session.TakeRequest());
        Assert.False(session.Outcome!.Confirmed);
    }
}
