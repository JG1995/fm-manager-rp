using System;
using System.Collections.Generic;
using System.Linq;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Adapter.UI;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.UI;

public sealed class NativeExistingPersonSelectorViewTests
{
    private const string BrowseHint = "Type at least two letters of a name to search the people in this career.";
    private const string NoResults = "No eligible real people match this search.";
    private const string SelectedRow = "virtualised-list__item--selected";

    private static readonly PersonRecord Alex = TestPeople.Record(
        1001,
        "Álex Sørensen",
        "Sørensen",
        new PersonHistory(
            new[]
            {
                new PlayingHistoryEntry("2025/26", "Synthetic Athletic", "Fictional Premier", 20, 5),
                new PlayingHistoryEntry("2024/25", "Fútbol Ñandú", "Liga Inventada", 1234, 0),
            },
            new[] { new NonPlayingHistoryEntry("2026 -", "Coach", "Synthetic Athletic") }),
        details: new PersonDetails(
            DateOfBirth: "12.3.1990",
            Nationality: "Danmark",
            SecondNationality: "España",
            CityOfBirth: "Århus",
            IsFemale: false,
            Job: "Player/Coach",
            Club: "Synthetic Athletic"),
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

    [Fact]
    public void Open_PutsTheDialogOnFmsModalLayer_BuiltFromFmsClasses()
    {
        var dialog = new Dialog();

        var backdrop = Assert.Single(dialog.ModalLayer.Children);
        Assert.Equal(new[] { "sipopup-container" }, backdrop.Classes);
        Assert.True(backdrop.FillsParent);
        var card = Assert.Single(backdrop.Children);
        Assert.Contains("notifications-modal-dialog-default-default", card.Classes);
        Assert.Equal(720, card.Width);
        Assert.Equal(85, card.MaxHeightPercent);

        var title = card.Children[0];
        Assert.Equal("Use Existing Person", title.Text);
        Assert.Contains("heading-md", title.Classes);
        Assert.Equal(FakeKind.TextField, dialog.Search.Kind);
        Assert.Equal(FakeKind.ScrollView, dialog.Results.Kind);
        Assert.Equal(FakeKind.ScrollView, dialog.Preview.Kind);
        Assert.Equal(new[] { "body-md", "global-text-secondary" }, dialog.Message.Classes.Take(2));

        var actions = card.Children[^1];
        Assert.Equal(
            new[] { "notifications-modal-dialog-actions-default-type-confirm", "row-direction-normal" },
            actions.Classes.Take(2));
        var cancel = dialog.Card.Button("Cancel");
        Assert.Contains("buttons-button-secondary-default", cancel.Classes);
        Assert.Equal(new[] { "label-md", "global-text-primary" }, Assert.Single(cancel.Children).Classes);
    }

    [Fact]
    public void Open_ShowsFmsModalLayer_WhichFmKeepsHiddenWhileItHoldsNoPanel()
    {
        var dialog = new Dialog();

        Assert.True(dialog.ModalLayer.Displayed);
        Assert.True(Assert.Single(dialog.ModalLayer.Children).IsShown);
    }

    [Fact]
    public void Close_HidesFmsModalLayerAgain_WhenNothingElseIsOnIt()
    {
        var dialog = new Dialog();

        dialog.View.Close();

        Assert.Empty(dialog.ModalLayer.Children);
        Assert.False(dialog.ModalLayer.Displayed);
    }

    [Fact]
    public void Close_LeavesFmsModalLayerShown_WhileFmHasAPanelOfItsOwnOnIt()
    {
        var dialog = new Dialog();
        var fmsOwn = new FakeElement(FakeKind.Element) { Name = "FmDialog" };
        dialog.ModalLayer.Add(fmsOwn);

        dialog.View.Close();

        Assert.Same(fmsOwn, Assert.Single(dialog.ModalLayer.Children));
        Assert.True(dialog.ModalLayer.Displayed);
    }

    [Fact]
    public void Open_WithoutAModalLayer_PutsTheDialogOnTheDocumentRoot()
    {
        var dialog = new Dialog(modalLayer: false);

        var backdrop = Assert.Single(dialog.Ui.Root!.Children);
        Assert.Contains("sipopup-container", backdrop.Classes);
        Assert.True(backdrop.IsShown);

        dialog.View.Close();

        // The root is no layer of FM's: it is never hidden.
        Assert.True(dialog.Ui.Root!.Displayed);
    }

    [Fact]
    public void BlankSelector_ShowsTheHint_AndOnlyCancel()
    {
        var dialog = new Dialog();

        Assert.Equal(new[] { "Use Existing Person", BrowseHint, "Cancel" }, dialog.Card.ShownTexts());
        Assert.True(dialog.Search.IsShown);
        Assert.False(dialog.Results.IsShown);
        Assert.False(dialog.Preview.IsShown);
        Assert.False(dialog.Error.IsShown);
        Assert.Equal(new[] { "Cancel" }, dialog.Card.ShownButtons().Select(button => button.Label));
    }

    [Theory]
    [InlineData(SelectorMode.Browse)]
    [InlineData(SelectorMode.Searching)]
    [InlineData(SelectorMode.Results)]
    [InlineData(SelectorMode.NoResults)]
    [InlineData(SelectorMode.LoadingPreview)]
    [InlineData(SelectorMode.Preview)]
    [InlineData(SelectorMode.Confirming)]
    public void Render_ShowsTheSessionsMessageAsItIs_WhateverTheMode(SelectorMode mode)
    {
        var dialog = new Dialog();

        dialog.View.Render(Snapshot(mode, "What the session says."));

        Assert.Equal("What the session says.", dialog.Message.Text);
        Assert.True(dialog.Message.IsShown);

        dialog.View.Render(Snapshot(mode, message: null));

        Assert.False(dialog.Message.IsShown);
    }

    [Fact]
    public void Searching_SaysSo_UntilTheResultsArrive()
    {
        var dialog = new Dialog();
        dialog.SearchPort.Answer("sø", Alex, Mia);

        dialog.Search.Type("sø");

        Assert.Equal("Searching…", dialog.Message.Text);
        Assert.True(dialog.Message.IsShown);
        Assert.Empty(dialog.Rows);

        dialog.Dispatcher.Pump();

        Assert.False(dialog.Message.IsShown);
        Assert.True(dialog.Results.IsShown);
        Assert.Equal(
            new[] { "Álex Sørensen — Player/Coach · Synthetic Athletic", "Mia O'Neil — No current role" },
            dialog.Rows.Select(row => row.Label));
    }

    [Fact]
    public void PeopleWhoMatchedButCannotBeSelected_AreToldUnderTheSearchField_WithTheirReasons()
    {
        var dialog = new Dialog();
        dialog.SearchPort.AnswerRows(
            "sø",
            PersonCandidate.Readable(TestPeople.SummaryOf(Alex)),
            PersonCandidate.Readable(TestPeople.Summary(1004, "Genny Generated", "Generated", new PersonTraits(true, false, false, false))),
            PersonCandidate.Unreadable(1009, "Person 1009 did not answer 'Surname'."));

        dialog.Search.Type("sø");
        dialog.Dispatcher.Pump();

        Assert.True(dialog.Message.IsShown);
        Assert.Equal(
            "2 more matched but cannot be selected: Generated people cannot be selected; Person 1009 did not answer 'Surname'.",
            dialog.Message.Text);
        Assert.Single(dialog.Rows);
        Assert.False(dialog.Error.IsShown);
    }

    [Fact]
    public void PeopleFmFoundButCouldNotBeRead_AreAnError_NotAnEmptyResult()
    {
        var dialog = new Dialog();
        dialog.SearchPort.AnswerRows("sø", PersonCandidate.Unreadable(1009, "Person 1009 did not answer 'Surname'."));

        dialog.Search.Type("sø");
        dialog.Dispatcher.Pump();

        Assert.True(dialog.Error.IsShown);
        Assert.Equal(
            "FM found people for this search, but they could not be read: Person 1009 did not answer 'Surname'.",
            dialog.Error.Text);
        Assert.False(dialog.Message.IsShown);
        Assert.False(dialog.Results.IsShown);
    }

    [Fact]
    public void ResultRows_AreFmListItems_AndTheHighlightedOneIsMarked()
    {
        var dialog = DialogWithResults(Alex, Mia);

        Assert.All(dialog.Rows, row =>
        {
            Assert.Equal(FakeKind.Button, row.Kind);
            Assert.Contains("list-popup__item", row.Classes);
            Assert.Equal(new[] { "body-md", "global-text-primary" }, Assert.Single(row.Children).Classes);
        });
        Assert.True(dialog.Rows[0].HasClass(SelectedRow));
        Assert.False(dialog.Rows[1].HasClass(SelectedRow));
    }

    [Fact]
    public void NoMatchingPeople_IsSaidAsSuch_AndIsNotAnError()
    {
        var dialog = new Dialog();

        dialog.Search.Type("zz");
        dialog.Dispatcher.Pump();

        Assert.Equal(NoResults, dialog.Message.Text);
        Assert.True(dialog.Message.IsShown);
        Assert.False(dialog.Error.IsShown);
        Assert.False(dialog.Results.IsShown);
    }

    [Fact]
    public void FailedSearch_ShowsTheErrorInItsOwnLine_NotAsAnEmptyResult()
    {
        var dialog = new Dialog();
        dialog.SearchPort.Fail("al", "FM did not answer the read of 'PersonList'.");

        dialog.Search.Type("al");
        dialog.Dispatcher.Pump();

        Assert.Equal("FM did not answer the read of 'PersonList'.", dialog.Error.Text);
        Assert.True(dialog.Error.IsShown);
        Assert.Equal(new[] { "body-md", "global-text-primary" }, dialog.Error.Classes.Take(2));
        Assert.False(dialog.Message.IsShown);
        Assert.DoesNotContain(NoResults, dialog.Card.ShownTexts());
    }

    [Fact]
    public void TruncatedResults_SayHowManyAreShown()
    {
        var dialog = new Dialog();
        dialog.SearchPort.Answer("al", truncated: true, Alex, Mia);

        dialog.Search.Type("al");
        dialog.Dispatcher.Pump();

        Assert.Equal("Showing the first 2 matches. Refine the search to narrow them.", dialog.Message.Text);
        Assert.True(dialog.Message.IsShown);
        Assert.Equal(2, dialog.Rows.Count);
    }

    [Fact]
    public void BlankSearchingNoResultErrorAndTruncatedStates_EachReadDifferently()
    {
        var blank = new Dialog();
        var searching = new Dialog();
        searching.Search.Type("al");
        var noResult = new Dialog();
        noResult.Search.Type("al");
        noResult.Dispatcher.Pump();
        var failed = new Dialog();
        failed.SearchPort.Fail("al", "FM did not answer the people search.");
        failed.Search.Type("al");
        failed.Dispatcher.Pump();
        var truncated = new Dialog();
        truncated.SearchPort.Answer("al", truncated: true, Alex);
        truncated.Search.Type("al");
        truncated.Dispatcher.Pump();

        var states = new[] { blank, searching, noResult, failed, truncated }
            .Select(dialog => string.Join("|", dialog.Card.ShownTexts()))
            .ToArray();

        Assert.Equal(states.Length, states.Distinct().Count());
    }

    [Fact]
    public void Preview_ShowsTheIdentityAndBothHistories()
    {
        var dialog = DialogWithResults(Alex);

        dialog.Rows[0].Press();
        Assert.Equal("Reading the selected person…", dialog.Message.Text);
        dialog.Dispatcher.Pump();

        Assert.Equal(
            new[]
            {
                "Álex Sørensen",
                "Date of birth: 12.3.1990",
                "Nationality: Danmark",
                "Second nationality: España",
                "City of birth: Århus",
                "Job: Player/Coach",
                "Club: Synthetic Athletic",
                "Playing history",
                "2025/26  Synthetic Athletic  Fictional Premier  Apps 20  Goals 5",
                "2024/25  Fútbol Ñandú  Liga Inventada  Apps 1234  Goals 0",
                "Non-playing history",
                "2026 -  Coach  Synthetic Athletic",
            },
            dialog.Preview.ShownTexts());
        var texts = dialog.Preview.Descendants().ToArray();
        Assert.Equal(new[] { "heading-md" }, texts.Single(text => text.Text == "Playing history").Classes.Take(1));
        Assert.Equal(new[] { "body-md", "global-text-primary" }, texts.Single(text => text.Text == "Job: Player/Coach").Classes);
        Assert.False(dialog.Search.IsShown);
        Assert.False(dialog.Results.IsShown);
        Assert.Equal(new[] { "Cancel", "Back", "Confirm" }, dialog.Card.ShownButtons().Select(button => button.Label));
        Assert.Contains("buttons-button-primary-default", dialog.Card.Button("Confirm").Classes);
        Assert.Contains("buttons-button-secondary-default", dialog.Card.Button("Back").Classes);
    }

    [Fact]
    public void Preview_OfAPersonWithoutHistory_SaysEachHistoryIsEmpty_AndLeavesOutTheDetailsFmHasNot()
    {
        var dialog = DialogWithResults(Mia, Ren);

        dialog.Rows[0].Press();
        dialog.Dispatcher.Pump();

        Assert.Equal(
            new[]
            {
                "Mia O'Neil",
                "Playing history",
                "No playing history is recorded for this person.",
                "Non-playing history",
                "No non-playing history is recorded for this person.",
            },
            dialog.Preview.ShownTexts());

        dialog.Card.Button("Back").Press();
        dialog.Rows[1].Press();
        dialog.Dispatcher.Pump();

        Assert.Equal(
            new[]
            {
                "若林 蓮",
                "Nationality: 日本",
                "Job: Head of Youth",
                "Club: Fútbol Ñandú",
                "Playing history",
                "No playing history is recorded for this person.",
                "Non-playing history",
                "2025 -  Head of Youth  Fútbol Ñandú",
            },
            dialog.Preview.ShownTexts());
    }

    [Fact]
    public void PreviewThatCannotBeRead_ShowsTheErrorAboveTheResults()
    {
        var dialog = DialogWithResults(Alex, Mia);
        dialog.Profiles.ReadFailure = "Person 1001 did not answer 'CareerStatsPerSeason'.";

        dialog.Rows[0].Press();
        dialog.Dispatcher.Pump();

        Assert.Equal("Person 1001 did not answer 'CareerStatsPerSeason'.", dialog.Error.Text);
        Assert.True(dialog.Error.IsShown);
        Assert.True(dialog.Results.IsShown);
        Assert.Equal(2, dialog.Rows.Count);
        Assert.False(dialog.Preview.IsShown);
    }

    [Fact]
    public void Keyboard_TypeDownDownEnter_PreviewsTheThirdResult()
    {
        var dialog = new Dialog();
        dialog.SearchPort.Answer("al", Alex, Mia, Ren);
        dialog.Profiles.Put(Ren);

        dialog.Search.Type("al");
        dialog.Dispatcher.Pump();
        Assert.True(dialog.Key(dialog.Search, "DownArrow"));
        Assert.True(dialog.Key(dialog.Search, "DownArrow"));

        Assert.Equal(new[] { false, false, true }, dialog.Rows.Select(row => row.HasClass(SelectedRow)));
        Assert.Equal(new[] { dialog.Rows[1], dialog.Rows[2] }, dialog.Ui.ScrolledTo);

        Assert.True(dialog.Key(dialog.Search, "Return"));

        Assert.True(dialog.Preview.IsShown);
        Assert.Equal("若林 蓮", dialog.Preview.ShownTexts()[0]);
    }

    [Fact]
    public void Keyboard_UpAtTheTop_KeepsTheFirstResult_AndKeypadEnterActivatesIt()
    {
        var dialog = DialogWithResults(Alex, Mia);

        Assert.True(dialog.Key(dialog.Search, "UpArrow"));
        Assert.True(dialog.Rows[0].HasClass(SelectedRow));

        Assert.True(dialog.Key(dialog.Search, "KeypadEnter"));

        Assert.Equal("Álex Sørensen", dialog.Preview.ShownTexts()[0]);
    }

    [Fact]
    public void Keyboard_LeavesTabSpaceAndTypingToFm()
    {
        var dialog = DialogWithResults(Alex, Mia);

        Assert.False(dialog.Key(dialog.Search, "Tab"));
        Assert.False(dialog.Key(dialog.Search, "Space"));
        Assert.False(dialog.Key(dialog.Search, "A"));
        Assert.False(dialog.Key(dialog.Rows[1], "DownArrow"));
        Assert.False(dialog.Key(dialog.Rows[1], "Return"));
        Assert.False(dialog.Key(dialog.Card.Button("Cancel"), "Return"));

        Assert.True(dialog.Rows[0].HasClass(SelectedRow));
        Assert.True(dialog.Results.IsShown);
        Assert.Empty(dialog.Closed);
    }

    [Fact]
    public void Keyboard_EnterOnConfirm_IsFmsOwnActivation_AndConfirms()
    {
        var dialog = DialogInPreview(Alex);
        var confirm = dialog.Card.Button("Confirm");
        Assert.Same(confirm, dialog.Ui.Focused);

        // The view does not take the key: UI Toolkit activates the focused button itself.
        Assert.False(dialog.Key(confirm, "Return"));
        confirm.Press();

        Assert.Equal("Checking the selected person…", dialog.Message.Text);
        Assert.False(confirm.Enabled);

        dialog.Dispatcher.Pump();

        var result = Assert.Single(dialog.Closed);
        Assert.True(result.Confirmed);
        Assert.Equal(1001, result.SelectedPerson!.Identity.Uid);
        Assert.Empty(dialog.ModalLayer.Children);
    }

    [Fact]
    public void Keyboard_EscapeStepsBackFromThePreview_ThenCancels()
    {
        var dialog = DialogInPreview(Alex);

        Assert.True(dialog.Key(dialog.Card.Button("Confirm"), "Escape"));

        Assert.Empty(dialog.Closed);
        Assert.True(dialog.Results.IsShown);
        Assert.False(dialog.Preview.IsShown);

        Assert.True(dialog.Key(dialog.Search, "Escape"));

        Assert.False(Assert.Single(dialog.Closed).Confirmed);
        Assert.Empty(dialog.ModalLayer.Children);
    }

    [Fact]
    public void Escape_CancelsFromEveryListState_WhereverTheFocusIs()
    {
        var blank = new Dialog();
        var results = DialogWithResults(Alex, Mia);
        var unavailable = new Dialog(new PersonSelectorSession("FM build 27.3.0 is not supported."));

        Assert.True(blank.Key(blank.Card.Button("Cancel"), "Escape"));
        Assert.True(results.Key(results.Rows[1], "Escape"));
        Assert.True(unavailable.Key(unavailable.Card.Button("Cancel"), "Escape"));

        Assert.All(new[] { blank, results, unavailable }, dialog =>
        {
            Assert.False(Assert.Single(dialog.Closed).Confirmed);
            Assert.Empty(dialog.ModalLayer.Children);
        });
    }

    [Fact]
    public void ClickedRow_IsPreviewed_WhateverRowWasHighlighted()
    {
        var dialog = DialogWithResults(Alex, Mia, Ren);
        dialog.Profiles.Put(Ren);

        dialog.Rows[2].Press();
        dialog.Dispatcher.Pump();

        Assert.Equal("若林 蓮", dialog.Preview.ShownTexts()[0]);

        dialog.Card.Button("Back").Press();

        Assert.Equal(new[] { false, false, true }, dialog.Rows.Select(row => row.HasClass(SelectedRow)));
    }

    [Fact]
    public void Focus_StartsInTheSearchField_AndStaysThereWhileResultsArrive()
    {
        var dialog = new Dialog();
        dialog.SearchPort.Answer("al", Alex);
        dialog.SearchPort.Answer("ale", Alex, Mia);

        dialog.Search.Type("al");
        dialog.Dispatcher.Pump();
        dialog.Search.Type("ale");
        dialog.Dispatcher.Pump();

        // The field is focused once: focusing it again would select what the user typed.
        Assert.Equal(new[] { dialog.Search }, dialog.Ui.FocusLog);
    }

    [Fact]
    public void Focus_MovesToConfirmInThePreview_AndBackToTheSearchFieldAfterIt()
    {
        var dialog = DialogInPreview(Alex);
        var confirm = dialog.Card.Button("Confirm");
        Assert.Same(confirm, dialog.Ui.Focused);

        dialog.Card.Button("Back").Press();

        Assert.Same(dialog.Search, dialog.Ui.Focused);
        Assert.Equal(new[] { dialog.Search, confirm, dialog.Search }, dialog.Ui.FocusLog);
    }

    [Fact]
    public void Focus_ReturnsToConfirm_WhenAConfirmationIsRejected()
    {
        var dialog = DialogInPreview(Alex);
        var confirm = dialog.Card.Button("Confirm");
        dialog.Profiles.Remove(1001);

        confirm.Press();
        dialog.Dispatcher.Pump();

        Assert.Empty(dialog.Closed);
        Assert.True(confirm.Enabled);
        Assert.Equal(
            "The selected person no longer resolves in the live new-career source: Person 1001 is not in this career.",
            dialog.Error.Text);
        Assert.True(dialog.Error.IsShown);
        Assert.Equal(new[] { dialog.Search, confirm, confirm }, dialog.Ui.FocusLog);
    }

    [Fact]
    public void Focus_ReturnsToTheSearchField_WhenAPreviewCouldNotBeRead()
    {
        var dialog = DialogWithResults(Alex);
        dialog.Profiles.ReadFailure = "Person 1001 did not answer 'CareerStatsPerSeason'.";

        dialog.Rows[0].Press();
        dialog.Dispatcher.Pump();

        Assert.Equal(new[] { dialog.Search, dialog.Search }, dialog.Ui.FocusLog);
    }

    [Fact]
    public void TypingAgain_ReplacesTheRows_AndKeepsThemWhileOnlyTheHighlightMoves()
    {
        var dialog = new Dialog();
        dialog.SearchPort.Answer("al", Alex, Mia);
        dialog.SearchPort.Answer("mi", Mia);
        dialog.Search.Type("al");
        dialog.Dispatcher.Pump();
        var first = dialog.Rows.ToArray();

        dialog.Key(dialog.Search, "DownArrow");

        Assert.Equal(first, dialog.Rows);

        dialog.Search.Type("mi");
        dialog.Dispatcher.Pump();

        Assert.Equal(new[] { "Mia O'Neil — No current role" }, dialog.Rows.Select(row => row.Label));
        Assert.DoesNotContain(dialog.Rows[0], first);
        Assert.True(dialog.Rows[0].HasClass(SelectedRow));
    }

    [Fact]
    public void UnavailableSelector_ShowsWhy_WithNothingToSearch()
    {
        var dialog = new Dialog(new PersonSelectorSession("FM build 27.3.0 is not supported."));

        Assert.Equal(
            new[] { "Use Existing Person", "FM build 27.3.0 is not supported.", "Cancel" },
            dialog.Card.ShownTexts());
        Assert.False(dialog.Search.IsShown);
        Assert.Same(dialog.Card.Button("Cancel"), dialog.Ui.Focused);

        dialog.Card.Button("Cancel").Press();

        Assert.False(Assert.Single(dialog.Closed).Confirmed);
    }

    [Fact]
    public void SearchField_CarriesFmsEditBoxLook()
    {
        var dialog = new Dialog();

        Assert.Contains("inputs-text-field-default-default-validation-default", dialog.Search.Classes);
        Assert.Contains("bindableeditbox", dialog.Search.Find("unity-text-input")!.Classes);
    }

    [Fact]
    public void Close_RemovesTheDialog_AndLaterRendersDrawNothing()
    {
        var dialog = DialogWithResults(Alex);

        dialog.Card.Button("Cancel").Press();

        Assert.Empty(dialog.ModalLayer.Children);
        Assert.False(Assert.Single(dialog.Closed).Confirmed);

        dialog.View.Render(new PersonSelectorSession().Snapshot);
        dialog.View.Close();

        Assert.Empty(dialog.ModalLayer.Children);
    }

    [Fact]
    public void Close_ThatFmRefuses_CanBeTriedAgain()
    {
        var dialog = new Dialog();
        dialog.Ui.Failures["Remove"] = new InvalidOperationException("The game refused the removal.");

        Assert.Throws<InvalidOperationException>(() => dialog.View.Close());
        Assert.True(dialog.View.IsOnScreen);

        dialog.Ui.Failures.Clear();
        dialog.View.Close();

        Assert.Empty(dialog.ModalLayer.Children);
        Assert.False(dialog.View.IsOnScreen);
    }

    [Fact]
    public void IsOnScreen_SaysWhetherTheDialogIsStillInFmsTree()
    {
        var dialog = new Dialog();
        Assert.True(dialog.View.IsOnScreen);

        dialog.Ui.Remove(Assert.Single(dialog.ModalLayer.Children));

        Assert.False(dialog.View.IsOnScreen);
    }

    private static Dialog DialogWithResults(params PersonRecord[] people)
    {
        var dialog = new Dialog();
        dialog.SearchPort.Answer("search", people);
        foreach (var person in people)
        {
            dialog.Profiles.Put(person);
        }

        dialog.Search.Type("search");
        dialog.Dispatcher.Pump();
        return dialog;
    }

    private static Dialog DialogInPreview(PersonRecord person)
    {
        var dialog = DialogWithResults(person);
        dialog.Rows[0].Press();
        dialog.Dispatcher.Pump();
        Assert.True(dialog.Preview.IsShown);
        return dialog;
    }

    /// <summary>The native view on a fake UI tree, driven by a real controller over fake ports.</summary>
    private static SelectorSnapshot Snapshot(SelectorMode mode, string? message) =>
        new(
            mode,
            "al",
            Array.Empty<PersonSearchResult>(),
            0,
            SelectorFocus.SearchInput,
            null,
            message,
            null,
            Array.Empty<ExcludedPerson>(),
            IsBusy: false,
            Truncated: false);

    private sealed class Dialog
    {
        public Dialog(PersonSelectorSession? session = null, bool modalLayer = true)
        {
            // FM keeps a layer that holds no panel out of the layout, and shows it when it attaches one.
            ModalLayer = new FakeElement(FakeKind.Element) { Name = "ModalDialog", Displayed = false };
            if (modalLayer)
            {
                Ui.Root!.Add(new FakeElement(FakeKind.Element) { Name = "Screens" }).Add(ModalLayer);
            }

            View = new NativeExistingPersonSelectorView(Ui, Ui.Root!);
            var controller = new ExistingPersonSelectorController(
                session ?? new PersonSelectorSession(),
                View,
                SearchPort,
                Profiles,
                new InlineRunner(),
                Dispatcher,
                Closed.Add);
            View.Bind(controller);
            controller.Open();
        }

        public FakeFmUi Ui { get; } = new();

        public FakeElement ModalLayer { get; }

        public NativeExistingPersonSelectorView View { get; }

        public FakePersonSearchPort SearchPort { get; } = new();

        public FakePersonProfilePort Profiles { get; } = new();

        public MainThreadDispatcher Dispatcher { get; } = new();

        public List<ExistingPersonSelectionResult> Closed { get; } = new();

        public FakeElement Card => Ui.Root!.Find("fmrp-selector")!.Children[0];

        public FakeElement Search => Ui.Root!.Find("fmrp-selector-search")!;

        public FakeElement Error => Ui.Root!.Find("fmrp-selector-error")!;

        public FakeElement Message => Ui.Root!.Find("fmrp-selector-message")!;

        public FakeElement Results => Ui.Root!.Find("fmrp-selector-results")!;

        public FakeElement Preview => Ui.Root!.Find("fmrp-selector-preview")!;

        public IReadOnlyList<FakeElement> Rows => Results.Children;

        /// <summary>Presses a key with the focus in <paramref name="focused"/> and lets the answers of any read arrive.</summary>
        public bool Key(FakeElement focused, string key)
        {
            var handled = FakeFmUi.PressKey(focused, key);
            Dispatcher.Pump();
            return handled;
        }
    }
}
