using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class ExistingPersonSelectorControllerTests
{
    private static readonly PersonRecord Alex = TestPeople.Record(
        1001,
        "Álex Sørensen",
        "Sørensen",
        new PersonHistory(
            new[] { new PlayingHistoryEntry("2025/26", "Synthetic Athletic", "Fictional Premier", 20, 5) },
            new[] { new NonPlayingHistoryEntry("2026 -", "Coach", "Synthetic Athletic") }),
        details: new PersonDetails(Job: "Player/Coach", Club: "Synthetic Athletic"),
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
        details: new PersonDetails(Job: "Scout", Club: "Fictional United"),
        recordHint: 18);

    [Fact]
    public void Open_DrawsTheBlankSelectorWithoutReadingAnything()
    {
        var selector = new Selector();

        selector.Controller.Open();

        var snapshot = Assert.Single(selector.View.Rendered);
        Assert.Equal(SelectorMode.Browse, snapshot.Mode);
        Assert.Empty(selector.Search.Queries);
        Assert.Empty(selector.Profiles.Reads);
    }

    [Fact]
    public void Typing_ShowsSearchingAtOnce_AndTheResultsOnceTheReadCameBack()
    {
        var selector = new Selector();
        selector.Search.Answer("sø", Alex, Mia);
        selector.Controller.Open();

        selector.Controller.SetSearchText(" sø ");

        Assert.Equal(SelectorMode.Searching, selector.View.Last.Mode);
        Assert.True(selector.View.Last.IsBusy);
        Assert.Equal(new[] { "sø" }, selector.Search.Queries);

        selector.Dispatcher.Pump();

        Assert.Equal(SelectorMode.Results, selector.View.Last.Mode);
        Assert.Equal(new[] { 1001, 1002 }, selector.View.Last.Results.Select(result => result.Uid));
        Assert.False(selector.View.Last.IsBusy);
    }

    [Fact]
    public void Typing_TooLittleToSearch_ReadsNothing()
    {
        var selector = new Selector();
        selector.Controller.Open();

        selector.Controller.SetSearchText("s");
        selector.Dispatcher.Pump();

        Assert.Equal(SelectorMode.Browse, selector.View.Last.Mode);
        Assert.Empty(selector.Search.Queries);
    }

    [Fact]
    public void SlowSearchSupersededByAnother_NeverShowsItsResults()
    {
        var selector = new Selector();
        selector.Search.Answer("al", Alex);
        selector.Search.Answer("mia", Mia);
        selector.Controller.Open();

        // Both reads finish before the game's thread gets to either answer.
        selector.Controller.SetSearchText("al");
        selector.Controller.SetSearchText("mia");
        selector.Dispatcher.Pump();

        Assert.Equal(new[] { "al", "mia" }, selector.Search.Queries);
        Assert.DoesNotContain(selector.View.Rendered, snapshot => snapshot.Results.Any(result => result.Uid == 1001));
        Assert.Equal(SelectorMode.Results, selector.View.Last.Mode);
        Assert.Equal(new[] { 1002 }, selector.View.Last.Results.Select(result => result.Uid));
    }

    [Fact]
    public void SearchSupersededWhileItIsBeingRead_NeverShowsItsResults()
    {
        var selector = new Selector();
        selector.Search.Answer("al", Alex);
        selector.Search.Answer("mia", Mia);
        selector.Controller.Open();
        selector.Search.DuringSearch = query =>
        {
            if (query == "al")
            {
                selector.Controller.SetSearchText("mia");
            }
        };

        selector.Controller.SetSearchText("al");
        selector.Dispatcher.Pump();

        Assert.DoesNotContain(selector.View.Rendered, snapshot => snapshot.Results.Any(result => result.Uid == 1001));
        Assert.Equal(new[] { 1002 }, selector.View.Last.Results.Select(result => result.Uid));
    }

    [Fact]
    public void SearchSupersededBeforeTheWorkerStartedIt_IsNotReadAtAll()
    {
        var worker = new QueuedRunner();
        var selector = new Selector(worker: worker);
        selector.Search.Answer("mia", Mia);
        selector.Controller.Open();

        selector.Controller.SetSearchText("al");
        selector.Controller.SetSearchText("mia");
        worker.RunAll();
        selector.Dispatcher.Pump();

        Assert.Equal(new[] { "mia" }, selector.Search.Queries);
        Assert.Equal(new[] { 1002 }, selector.View.Last.Results.Select(result => result.Uid));
    }

    [Fact]
    public void FailedSearch_ShowsItsError_AndTypingAgainRecovers()
    {
        var selector = new Selector();
        selector.Search.Fail("al", "FM did not answer the read of 'PersonList'.");
        selector.Search.Answer("ale", Alex);
        selector.Controller.Open();

        selector.Controller.SetSearchText("al");
        selector.Dispatcher.Pump();

        Assert.Equal(SelectorMode.SearchFailed, selector.View.Last.Mode);
        Assert.Equal("FM did not answer the read of 'PersonList'.", selector.View.Last.Error);
        Assert.Empty(selector.View.Last.Results);

        selector.Controller.SetSearchText("ale");
        selector.Dispatcher.Pump();

        Assert.Equal(SelectorMode.Results, selector.View.Last.Mode);
        Assert.Null(selector.View.Last.Error);
        Assert.Equal(new[] { 1001 }, selector.View.Last.Results.Select(result => result.Uid));
    }

    [Fact]
    public void SearchWithoutEligiblePeople_IsNoResultsAndNotAnError()
    {
        var selector = new Selector();
        selector.Controller.Open();

        selector.Controller.SetSearchText("zz");
        selector.Dispatcher.Pump();

        Assert.Equal(SelectorMode.NoResults, selector.View.Last.Mode);
        Assert.Null(selector.View.Last.Error);
    }

    [Fact]
    public void Activate_ReadsTheHighlightedPerson_AndShowsBothHistories()
    {
        var selector = SelectorWithResults(Alex, Mia);

        selector.Controller.Execute(SelectorCommand.Activate);

        Assert.Equal(SelectorMode.LoadingPreview, selector.View.Last.Mode);
        Assert.Equal((1001, (int?)11), Assert.Single(selector.Profiles.Reads));

        selector.Dispatcher.Pump();

        var preview = selector.View.Last.Preview!;
        Assert.Equal(SelectorMode.Preview, selector.View.Last.Mode);
        Assert.Equal(Alex, preview.Person);
        Assert.False(preview.PlayingHistoryIsEmpty);
        Assert.False(preview.NonPlayingHistoryIsEmpty);
        Assert.Equal("Fictional Premier", Assert.Single(preview.Person.History!.Playing).Division);
        Assert.Equal("Coach", Assert.Single(preview.Person.History!.NonPlaying).Role);
    }

    [Fact]
    public void Preview_SaysWhichHistoriesAreGenuinelyEmpty()
    {
        var onlyNonPlaying = SelectorWithResults(Ren);
        onlyNonPlaying.Controller.Execute(SelectorCommand.Activate);
        onlyNonPlaying.Dispatcher.Pump();

        var neither = SelectorWithResults(Mia);
        neither.Controller.Execute(SelectorCommand.Activate);
        neither.Dispatcher.Pump();

        Assert.True(onlyNonPlaying.View.Last.Preview!.PlayingHistoryIsEmpty);
        Assert.False(onlyNonPlaying.View.Last.Preview!.NonPlayingHistoryIsEmpty);
        Assert.True(neither.View.Last.Preview!.PlayingHistoryIsEmpty);
        Assert.True(neither.View.Last.Preview!.NonPlayingHistoryIsEmpty);
    }

    [Fact]
    public void PreviewThatCannotBeRead_ReturnsToTheResultsWithTheError()
    {
        var selector = SelectorWithResults(Alex, Mia);
        selector.Profiles.ReadFailure = "Person 1001 did not answer 'CareerStatsPerSeason'.";

        selector.Controller.Execute(SelectorCommand.Activate);
        selector.Dispatcher.Pump();

        Assert.Equal(SelectorMode.Results, selector.View.Last.Mode);
        Assert.Equal("Person 1001 did not answer 'CareerStatsPerSeason'.", selector.View.Last.Error);
        Assert.Null(selector.View.Last.Preview);
        Assert.Equal(2, selector.View.Last.Results.Count);
    }

    [Fact]
    public void PreviewOfAPersonWhoLeftTheCareer_ReturnsToTheResultsWithTheError()
    {
        var selector = SelectorWithResults(Alex);
        selector.Profiles.Remove(1001);

        selector.Controller.Execute(SelectorCommand.Activate);
        selector.Dispatcher.Pump();

        Assert.Equal(SelectorMode.Results, selector.View.Last.Mode);
        Assert.Equal("Person 1001 is not in this career.", selector.View.Last.Error);
    }

    [Fact]
    public void ChooseResult_PreviewsTheClickedRow()
    {
        var selector = SelectorWithResults(Alex, Mia, Ren);

        selector.Controller.ChooseResult(2);
        selector.Dispatcher.Pump();

        Assert.Equal(SelectorMode.Preview, selector.View.Last.Mode);
        Assert.Equal(Ren, selector.View.Last.Preview!.Person);
        Assert.Equal(2, selector.View.Last.FocusedResultIndex);
    }

    [Fact]
    public void ChooseResult_ForARowThatIsNotShown_ReadsNothing()
    {
        var selector = SelectorWithResults(Alex);

        selector.Controller.ChooseResult(5);
        selector.Dispatcher.Pump();

        Assert.Equal(SelectorMode.Results, selector.View.Last.Mode);
        Assert.Empty(selector.Profiles.Reads);
    }

    [Fact]
    public void Confirm_ReadsThePersonAgain_AndClosesWithTheLiveRecord()
    {
        var selector = SelectorInPreview(Alex);
        var live = Alex with { RecordHint = 99 };
        selector.Profiles.Put(live);

        selector.Controller.Execute(SelectorCommand.Confirm);

        Assert.Equal(SelectorMode.Confirming, selector.View.Last.Mode);
        Assert.Empty(selector.Closed);

        selector.Dispatcher.Pump();

        var result = Assert.Single(selector.Closed);
        Assert.True(result.Confirmed);
        Assert.Same(live, result.SelectedPerson);
        Assert.Equal(1, selector.View.CloseCount);
        Assert.Equal(new[] { (1001, (int?)11), (1001, (int?)11) }, selector.Profiles.Reads);
    }

    [Fact]
    public void Confirm_WhenThePersonChangedLive_StaysInThePreviewWithTheReason()
    {
        var selector = SelectorInPreview(Alex);
        selector.Profiles.Put(Alex with { History = PersonHistory.Empty });

        selector.Controller.Execute(SelectorCommand.Confirm);
        selector.Dispatcher.Pump();

        Assert.Empty(selector.Closed);
        Assert.Equal(SelectorMode.Preview, selector.View.Last.Mode);
        Assert.Equal(
            "The selected person changed in the live new-career source. Review the selection again.",
            selector.View.Last.Error);
    }

    [Fact]
    public void Confirm_WhenThePersonNoLongerResolves_StaysInThePreviewWithTheReason()
    {
        var gone = SelectorInPreview(Alex);
        gone.Profiles.Remove(1001);
        var unreadable = SelectorInPreview(Alex);
        unreadable.Profiles.ReadFailure = "FM did not answer the read of 'UniqueId'.";

        gone.Controller.Execute(SelectorCommand.Confirm);
        gone.Dispatcher.Pump();
        unreadable.Controller.Execute(SelectorCommand.Confirm);
        unreadable.Dispatcher.Pump();

        Assert.Empty(gone.Closed);
        Assert.Equal(SelectorMode.Preview, gone.View.Last.Mode);
        Assert.Equal(
            "The selected person no longer resolves in the live new-career source: Person 1001 is not in this career.",
            gone.View.Last.Error);
        Assert.Empty(unreadable.Closed);
        Assert.Equal(
            "The selected person no longer resolves in the live new-career source: FM did not answer the read of 'UniqueId'.",
            unreadable.View.Last.Error);
    }

    [Fact]
    public void Back_ReturnsFromThePreviewToTheResults()
    {
        var selector = SelectorInPreview(Alex);

        selector.Controller.Execute(SelectorCommand.Back);

        Assert.Equal(SelectorMode.Results, selector.View.Last.Mode);
        Assert.Null(selector.View.Last.Preview);
        Assert.Empty(selector.Closed);
    }

    [Fact]
    public void Escape_ClosesCancelledFromEveryMode()
    {
        foreach (var (mode, selector) in SelectorsInEveryMode())
        {
            Assert.Equal(mode, selector.View.Last.Mode);
            var rendered = selector.View.Rendered.Count;

            selector.Controller.HandleKey(SelectorInputKey.Escape);
            selector.Dispatcher.Pump();

            var result = Assert.Single(selector.Closed);
            Assert.False(result.Confirmed);
            Assert.Null(result.SelectedPerson);
            Assert.Equal(1, selector.View.CloseCount);
            Assert.Equal(rendered, selector.View.Rendered.Count);
        }
    }

    [Fact]
    public void Keys_MoveTheHighlightAndActivateIt()
    {
        var selector = SelectorWithResults(Alex, Mia, Ren);

        selector.Controller.HandleKey(SelectorInputKey.DownArrow);
        selector.Controller.HandleKey(SelectorInputKey.DownArrow);
        selector.Controller.HandleKey(SelectorInputKey.UpArrow);
        Assert.Equal(1, selector.View.Last.FocusedResultIndex);

        selector.Controller.HandleKey(SelectorInputKey.Enter);
        selector.Dispatcher.Pump();

        Assert.Equal(SelectorMode.Preview, selector.View.Last.Mode);
        Assert.Equal(Mia, selector.View.Last.Preview!.Person);
    }

    [Fact]
    public void UnknownKey_Throws()
    {
        var selector = new Selector();

        Assert.Throws<ArgumentOutOfRangeException>(() => selector.Controller.HandleKey((SelectorInputKey)99));
    }

    [Fact]
    public void NewerText_CancelsTheSearchThatIsRunning_AndOnlyTheNewerAnswerIsShown()
    {
        var worker = new QueuedRunner();
        var selector = new Selector(worker: worker);
        selector.Search.Answer("al", Alex, Mia);
        selector.Search.Answer("alex", Alex);
        var cancelledWhileItRan = false;
        selector.Search.DuringSearch = query =>
        {
            if (query == "al")
            {
                // The user types on while the worker waits for FM's answer to "al".
                selector.Controller.SetSearchText("alex");
                cancelledWhileItRan = selector.Search.Cancellations[0].IsCancellationRequested;
            }
        };
        selector.Controller.Open();

        selector.Controller.SetSearchText("al");
        worker.RunAll();
        selector.Dispatcher.Pump();

        Assert.True(cancelledWhileItRan);
        Assert.Equal(new[] { "al", "alex" }, selector.Search.Queries);
        Assert.False(selector.Search.Cancellations[1].IsCancellationRequested);
        Assert.Equal(SelectorMode.Results, selector.View.Last.Mode);
        Assert.Equal(new[] { Alex.Identity.Uid }, selector.View.Last.Results.Select(result => result.Uid));
        Assert.DoesNotContain(selector.View.Rendered, snapshot => snapshot.Results.Count == 2);
        Assert.DoesNotContain(selector.View.Rendered, snapshot => snapshot.Error is not null);
    }

    [Fact]
    public void TextTooShortToSearch_CancelsTheSearchThatIsRunning_BecauseNothingWaitsForIt()
    {
        var worker = new QueuedRunner();
        var selector = new Selector(worker: worker);
        selector.Search.Answer("al", Alex);
        var cancelledWhileItRan = false;
        selector.Search.DuringSearch = _ =>
        {
            selector.Controller.SetSearchText("a");
            cancelledWhileItRan = selector.Search.Cancellations[0].IsCancellationRequested;
        };
        selector.Controller.Open();

        selector.Controller.SetSearchText("al");
        worker.RunAll();
        selector.Dispatcher.Pump();

        Assert.True(cancelledWhileItRan);
        Assert.Equal(SelectorMode.Browse, selector.View.Last.Mode);
        Assert.Null(selector.View.Last.Error);
    }

    [Fact]
    public void ClosingTheSelector_CancelsTheSearchThatIsRunning()
    {
        var worker = new QueuedRunner();
        var selector = new Selector(worker: worker);
        var cancelledWhileItRan = false;
        selector.Search.DuringSearch = _ =>
        {
            selector.Controller.Execute(SelectorCommand.Cancel);
            cancelledWhileItRan = selector.Search.Cancellations[0].IsCancellationRequested;
        };
        selector.Controller.Open();

        selector.Controller.SetSearchText("al");
        worker.RunAll();
        selector.Dispatcher.Pump();

        Assert.True(cancelledWhileItRan);
        Assert.Single(selector.Closed);
    }

    [Fact]
    public void SearchThatRunsToItsEnd_IsNotCancelled()
    {
        var selector = new Selector();
        selector.Search.Answer("al", Alex);
        selector.Controller.Open();

        selector.Controller.SetSearchText("al");
        selector.Dispatcher.Pump();

        Assert.False(selector.Search.Cancellations.Single().IsCancellationRequested);
        Assert.Equal(SelectorMode.Results, selector.View.Last.Mode);
    }

    [Fact]
    public void SearchPortThatThrows_BecomesAVisibleError()
    {
        var selector = new Selector();
        selector.Search.DuringSearch = _ => throw new TimeoutException("The game did not answer in time.");
        selector.Controller.Open();

        selector.Controller.SetSearchText("al");
        selector.Dispatcher.Pump();

        Assert.Equal(SelectorMode.SearchFailed, selector.View.Last.Mode);
        Assert.Equal("The live read failed: The game did not answer in time.", selector.View.Last.Error);
        Assert.Empty(selector.Closed);
    }

    [Fact]
    public void ReadThatThrowsWhatTheGameThrew_SaysWhyInOneLine()
    {
        var selector = new Selector();
        selector.Search.DuringSearch = _ => throw new TargetInvocationException(new InvalidOperationException(
            "The search reference is gone.\n--- BEGIN IL2CPP STACK TRACE ---\n  at FM.UI.SearchReference.get_Name"));
        selector.Controller.Open();

        selector.Controller.SetSearchText("al");
        selector.Dispatcher.Pump();

        Assert.Equal("The live read failed: The search reference is gone.", selector.View.Last.Error);
    }

    [Fact]
    public void ProfilePortThatThrows_BecomesAVisibleError_WhilePreviewingAndWhileConfirming()
    {
        var previewing = SelectorWithResults(Alex, profiles: new ThrowingProfilePort());
        previewing.Controller.Execute(SelectorCommand.Activate);
        previewing.Dispatcher.Pump();

        var throwing = new ThrowingProfilePort { Person = Alex };
        var confirming = SelectorWithResults(Alex, profiles: throwing);
        confirming.Controller.Execute(SelectorCommand.Activate);
        confirming.Dispatcher.Pump();
        throwing.Person = null;
        confirming.Controller.Execute(SelectorCommand.Confirm);
        confirming.Dispatcher.Pump();

        Assert.Equal(SelectorMode.Results, previewing.View.Last.Mode);
        Assert.Equal("The live read failed: The profile read broke.", previewing.View.Last.Error);
        Assert.Equal(SelectorMode.Preview, confirming.View.Last.Mode);
        Assert.Equal("The live read failed: The profile read broke.", confirming.View.Last.Error);
        Assert.Empty(confirming.Closed);
    }

    [Fact]
    public void AfterClose_NothingIsRenderedAndNothingIsRead()
    {
        var selector = new Selector();
        selector.Search.Answer("al", Alex);
        selector.Controller.Open();
        selector.Controller.SetSearchText("al");

        // The answer of the search is still on its way to the game's thread when the user cancels.
        selector.Controller.Execute(SelectorCommand.Cancel);
        var rendered = selector.View.Rendered.Count;
        selector.Dispatcher.Pump();
        selector.Controller.SetSearchText("mia");
        selector.Controller.Execute(SelectorCommand.Activate);
        selector.Controller.ChooseResult(0);
        selector.Controller.HandleKey(SelectorInputKey.Enter);
        selector.Dispatcher.Pump();

        Assert.Equal(rendered, selector.View.Rendered.Count);
        Assert.Equal(new[] { "al" }, selector.Search.Queries);
        Assert.Single(selector.Closed);
        Assert.Equal(1, selector.View.CloseCount);
    }

    [Fact]
    public void Close_DropsReadsTheWorkerHasNotStarted_AndDisposesTheSearchOnTheWorker()
    {
        var worker = new QueuedRunner();
        var selector = new Selector(worker: worker);
        selector.Controller.Open();
        selector.Controller.SetSearchText("al");

        selector.Controller.Execute(SelectorCommand.Cancel);

        Assert.Single(selector.Closed);
        Assert.False(selector.Search.Disposed);

        worker.RunAll();
        selector.Dispatcher.Pump();

        Assert.True(selector.Search.Disposed);
        Assert.Empty(selector.Search.Queries);
    }

    [Fact]
    public void ShorteningTheTextBelowASearch_DropsTheReadTheWorkerHasNotStarted()
    {
        var worker = new QueuedRunner();
        var selector = new Selector(worker: worker);
        selector.Controller.Open();

        selector.Controller.SetSearchText("al");
        selector.Controller.SetSearchText("a");
        worker.RunAll();
        selector.Dispatcher.Pump();

        Assert.Empty(selector.Search.Queries);
        Assert.Equal(SelectorMode.Browse, selector.View.Last.Mode);
    }

    [Fact]
    public void ViewThatFailsToDraw_DoesNotLoseTheReadTheSessionWaitsFor()
    {
        var selector = SelectorWithResults(Alex, Mia);
        selector.View.RenderFailure = new InvalidOperationException("The game refused the draw.");

        Assert.Throws<InvalidOperationException>(() => selector.Controller.ChooseResult(1));

        // The preview was asked for all the same, so the selector is not left waiting for ever.
        selector.View.RenderFailure = null;
        selector.Dispatcher.Pump();

        Assert.Equal(SelectorMode.Preview, selector.View.Last.Mode);
        Assert.Equal(Mia, selector.View.Last.Preview!.Person);
    }

    [Fact]
    public void ViewThatFailsToClose_StillTellsTheOwner_AndDisposesTheSearch()
    {
        var selector = SelectorWithResults(Alex);
        selector.View.CloseFailure = new InvalidOperationException("The game refused the removal.");

        Assert.Throws<InvalidOperationException>(() => selector.Controller.Execute(SelectorCommand.Cancel));

        Assert.False(Assert.Single(selector.Closed).Confirmed);
        Assert.True(selector.Search.Disposed);

        selector.Controller.SetSearchText("mia");
        selector.Dispatcher.Pump();

        Assert.Single(selector.Closed);
        Assert.Equal(new[] { "search" }, selector.Search.Queries);
    }

    [Fact]
    public void PeopleWithTheSameName_AreChosenByUid()
    {
        var selector = SelectorWithResults(Alex, OtherAlex);
        Assert.Equal(
            new[] { "Álex Sørensen", "Álex Sørensen" },
            selector.View.Last.Results.Select(result => result.DisplayName));

        selector.Controller.HandleKey(SelectorInputKey.DownArrow);
        selector.Controller.HandleKey(SelectorInputKey.Enter);
        selector.Dispatcher.Pump();
        selector.Controller.Execute(SelectorCommand.Confirm);
        selector.Dispatcher.Pump();

        Assert.Equal((1008, (int?)18), selector.Profiles.Reads[0]);
        var result = Assert.Single(selector.Closed);
        Assert.Equal(1008, result.SelectedPerson!.Identity.Uid);
    }

    [Fact]
    public void UnicodeNamesAndHistory_ReachTheViewUnchanged()
    {
        var selector = SelectorWithResults(Ren);

        var row = Assert.Single(selector.View.Last.Results);
        Assert.Equal("若林 蓮", row.DisplayName);
        Assert.Equal("Head of Youth · Fútbol Ñandú", row.RoleContext);

        selector.Controller.Execute(SelectorCommand.Activate);
        selector.Dispatcher.Pump();

        var preview = selector.View.Last.Preview!;
        Assert.Equal("若林 蓮", preview.DisplayName);
        Assert.Equal("日本", preview.Person.Details!.Nationality);
        Assert.Equal("Fútbol Ñandú", Assert.Single(preview.Person.History!.NonPlaying).Club);
    }

    [Fact]
    public void UnavailableSelector_ShowsWhy_AndOnlyCloses()
    {
        var selector = new Selector(new PersonSelectorSession("FM build 27.3.0 is not supported."));
        selector.Controller.Open();

        selector.Controller.SetSearchText("al");
        selector.Dispatcher.Pump();

        Assert.Equal(SelectorMode.Unavailable, selector.View.Last.Mode);
        Assert.Equal("FM build 27.3.0 is not supported.", selector.View.Last.Error);
        Assert.Empty(selector.Search.Queries);

        selector.Controller.Execute(SelectorCommand.Cancel);

        Assert.False(Assert.Single(selector.Closed).Confirmed);
    }

    private static Selector SelectorWithResults(params PersonRecord[] people) =>
        SelectorWithResults(people, profiles: null);

    private static Selector SelectorWithResults(PersonRecord person, IPersonProfilePort profiles) =>
        SelectorWithResults(new[] { person }, profiles);

    private static Selector SelectorWithResults(PersonRecord[] people, IPersonProfilePort? profiles)
    {
        var selector = new Selector(profiles: profiles);
        selector.Search.Answer("search", people);
        foreach (var person in people)
        {
            selector.Profiles.Put(person);
        }

        selector.Controller.Open();
        selector.Controller.SetSearchText("search");
        selector.Dispatcher.Pump();
        return selector;
    }

    private static Selector SelectorInPreview(PersonRecord person)
    {
        var selector = SelectorWithResults(person);
        selector.Controller.Execute(SelectorCommand.Activate);
        selector.Dispatcher.Pump();
        Assert.Equal(SelectorMode.Preview, selector.View.Last.Mode);
        return selector;
    }

    /// <summary>One selector per mode. The busy ones have a read whose answer has not reached the game's thread yet.</summary>
    private static IEnumerable<(SelectorMode Mode, Selector Selector)> SelectorsInEveryMode()
    {
        var browse = new Selector();
        browse.Controller.Open();
        yield return (SelectorMode.Browse, browse);

        var searching = new Selector();
        searching.Controller.Open();
        searching.Controller.SetSearchText("search");
        yield return (SelectorMode.Searching, searching);

        yield return (SelectorMode.Results, SelectorWithResults(Alex, Mia));
        yield return (SelectorMode.NoResults, SelectorWithResults());

        var searchFailed = new Selector();
        searchFailed.Search.Fail("search", "FM did not answer the people search.");
        searchFailed.Controller.Open();
        searchFailed.Controller.SetSearchText("search");
        searchFailed.Dispatcher.Pump();
        yield return (SelectorMode.SearchFailed, searchFailed);

        var loadingPreview = SelectorWithResults(Alex);
        loadingPreview.Controller.Execute(SelectorCommand.Activate);
        yield return (SelectorMode.LoadingPreview, loadingPreview);

        yield return (SelectorMode.Preview, SelectorInPreview(Alex));

        var confirming = SelectorInPreview(Alex);
        confirming.Controller.Execute(SelectorCommand.Confirm);
        yield return (SelectorMode.Confirming, confirming);

        var unavailable = new Selector(new PersonSelectorSession("FM build 27.3.0 is not supported."));
        unavailable.Controller.Open();
        yield return (SelectorMode.Unavailable, unavailable);
    }

    /// <summary>A controller over fakes: reads run at once, and their answers wait until the test pumps the dispatcher.</summary>
    private sealed class Selector
    {
        public Selector(
            PersonSelectorSession? session = null,
            IBackgroundRunner? worker = null,
            IPersonProfilePort? profiles = null)
        {
            Controller = new ExistingPersonSelectorController(
                session ?? new PersonSelectorSession(),
                View,
                Search,
                profiles ?? Profiles,
                worker ?? new InlineRunner(),
                Dispatcher,
                Closed.Add);
        }

        public RecordingView View { get; } = new();

        public FakePersonSearchPort Search { get; } = new();

        public FakePersonProfilePort Profiles { get; } = new();

        public MainThreadDispatcher Dispatcher { get; } = new();

        public List<ExistingPersonSelectionResult> Closed { get; } = new();

        public ExistingPersonSelectorController Controller { get; }
    }

    private sealed class RecordingView : IExistingPersonSelectorView
    {
        public List<SelectorSnapshot> Rendered { get; } = new();

        public int CloseCount { get; private set; }

        public SelectorSnapshot Last => Rendered[^1];

        /// <summary>Thrown instead of drawing, as a call into the game can.</summary>
        public Exception? RenderFailure { get; set; }

        public Exception? CloseFailure { get; set; }

        public void Render(SelectorSnapshot snapshot)
        {
            if (RenderFailure is not null)
            {
                throw RenderFailure;
            }

            Rendered.Add(snapshot);
        }

        public void Close()
        {
            CloseCount++;
            if (CloseFailure is not null)
            {
                throw CloseFailure;
            }
        }
    }

    /// <summary>Answers <see cref="Person"/> while one is set and throws otherwise, as a read does when the game's thread stalls.</summary>
    private sealed class ThrowingProfilePort : IPersonProfilePort
    {
        public PersonRecord? Person { get; set; }

        public CreationReadResult<PersonRecord> ReadPerson(int uid, int? recordHint) =>
            Person is null
                ? throw new InvalidOperationException("The profile read broke.")
                : CreationReadResult.Success(Person);
    }
}
