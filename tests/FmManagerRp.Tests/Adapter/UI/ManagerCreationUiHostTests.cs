using System;
using System.Collections.Generic;
using System.Linq;
using FmManagerRp.Adapter.Lifecycle;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Adapter.UI;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.Operations;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.UI;

public sealed class ManagerCreationUiHostTests : IDisposable
{
    private const string ActionRow = "fmrp-existing-person-action";
    private const string Notice = "fmrp-notice";
    private const string VerifiedStatus = "Manager identity verified. The operation is ready for history transfer.";

    private static readonly PersonRecord Alex = TestPeople.Record(
        1001,
        "Álex Sørensen",
        "Sørensen",
        new PersonHistory(
            new[] { new PlayingHistoryEntry("2025/26", "Synthetic Athletic", "Fictional Premier", 20, 5) },
            Array.Empty<NonPlayingHistoryEntry>()),
        details: new PersonDetails(Nationality: "Danmark", Job: "Player", Club: "Synthetic Athletic"),
        recordHint: 11);

    private readonly TemporaryJournal _journal = new();
    private readonly FakeFmUi _ui = new();
    private readonly ManualClock _clock = new();
    private readonly MainThreadDispatcher _dispatcher = new();
    private readonly FakePersonProfilePort _profiles = new();
    private readonly FakeManagerCreationPort _fm = new();
    private readonly FakeCompatibilityGuard _compatibility = new();
    private readonly List<FakePersonSearchPort> _searches = new();
    // FM keeps a layer that holds no panel out of the layout, and shows it when it attaches one.
    private readonly FakeElement _modalLayer = new(FakeKind.Element) { Name = "ModalDialog", Displayed = false };
    private readonly List<string> _shown = new();
    private SelectionLifecycle _lifecycle = null!;
    private Exception? _searchFailure;

    public ManagerCreationUiHostTests()
    {
        _ui.Root!.Add(_modalLayer);
        _profiles.Put(Alex);
    }

    public void Dispose() => _journal.Dispose();

    [Fact]
    public void Tick_WithTheNameStepOpen_PutsTheActionRightAfterTheStepsHeader()
    {
        var content = OpenNameStep();
        using var host = Host();

        host.Tick();

        Assert.Equal(new[] { "Header", ActionRow, "step1-frame" }, content.Children.Select(child => child.Name));
        var row = content.Children[1];
        Assert.Contains("row-direction-normal", row.Classes);
        var button = Assert.Single(row.ShownButtons());
        Assert.Equal("Use Existing Person", button.Label);
        Assert.Contains("buttons-button-secondary-default", button.Classes);
        Assert.Equal(new[] { "label-md", "global-text-primary" }, Assert.Single(button.Children).Classes);
        var status = row.Children[1];
        Assert.Equal(FakeKind.Text, status.Kind);
        Assert.Equal(new[] { "body-md", "global-text-secondary" }, status.Classes);
        Assert.Equal(string.Empty, status.Text);
    }

    [Fact]
    public void Tick_WhenTheStepHasNoHeaderChild_PutsTheActionFirst()
    {
        var content = OpenNameStep(header: false);
        content.Find("first-name")!.Add(new FakeElement(FakeKind.Element) { Name = "Header" });
        using var host = Host();

        host.Tick();

        Assert.Equal(new[] { ActionRow, "step1-frame" }, content.Children.Select(child => child.Name));
    }

    [Fact]
    public void Tick_WithoutTheNameStep_AttachesNothing()
    {
        var other = new FakeElement(FakeKind.Element) { Name = "Content" }
            .Add(new FakeElement(FakeKind.Element) { Name = "Header" });
        _ui.Root!.Add(other);
        using var host = Host();

        host.Tick();

        Assert.Null(_ui.Root.Find(ActionRow));
        Assert.Empty(_shown);
    }

    [Fact]
    public void Tick_WhenTheNameFieldsAreNotInsideAContentElement_AttachesNothing()
    {
        _ui.Root!.Add(new FakeElement(FakeKind.Element) { Name = "NameStep" }
            .Add(new FakeElement(FakeKind.Element) { Name = "first-name-template" }));
        using var host = Host();

        host.Tick();

        Assert.Null(_ui.Root.Find(ActionRow));
        Assert.Empty(_shown);
    }

    [Fact]
    public void Tick_WithoutAUiDocument_DoesNothing_AndIsNoFailure()
    {
        _ui.Root = null;
        using var host = Host();

        host.Tick();
        _clock.Advance(TimeSpan.FromSeconds(1));
        host.Tick();

        Assert.Empty(_shown);
    }

    [Fact]
    public void NameStepInAnotherDocumentThanTheFirst_GetsTheAction_AndTheSelectorOnThatDocumentsModalLayer()
    {
        var otherModalLayer = new FakeElement(FakeKind.Element) { Name = "ModalDialog" };
        _ui.OtherDocuments.Add(new FakeElement(FakeKind.Element) { IsDocumentRoot = true }
            .Add(new FakeElement(FakeKind.Element) { Name = "Content" }.Add(new FakeElement(FakeKind.Element) { Name = "Header" }))
            .Add(otherModalLayer));
        var content = OpenNameStep();
        using var host = Host();

        host.Tick();
        content.Button("Use Existing Person").Press();

        Assert.Null(_ui.OtherDocuments[0].Find(ActionRow));
        Assert.Empty(otherModalLayer.Children);
        Assert.Single(_modalLayer.Children);
    }

    [Fact]
    public void Tick_WhenLookingAtTheScreenFails_SaysSoOnce_AndTriesAgain()
    {
        var content = OpenNameStep();
        using var host = Host();
        _ui.Failures["Find"] = new InvalidOperationException("FM interop member 'UQueryExtensions.Q' is unavailable.\nat native");

        for (var tick = 0; tick < 5; tick++)
        {
            host.Tick();
            _clock.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.Equal(
            new[]
            {
                "The existing-person action could not be added to manager creation: "
                + "FM interop member 'UQueryExtensions.Q' is unavailable.",
            },
            _shown);

        _ui.Failures.Clear();
        host.Tick();

        Assert.NotNull(content.Find(ActionRow));
    }

    [Fact]
    public void Tick_WhileTheActionIsThere_AddsNoSecondOne()
    {
        var content = OpenNameStep();
        using var host = Host();

        for (var tick = 0; tick < 5; tick++)
        {
            host.Tick();
            _clock.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.Single(content.Children, child => child.Name == ActionRow);
    }

    [Fact]
    public void Tick_AfterFmRebuiltTheStep_PutsTheActionBack_WithItsStatus()
    {
        var first = OpenNameStep();
        using var host = Host();
        host.Tick();
        host.ShowStatus("Filled from Álex Sørensen.");

        _ui.Remove(first.Parent!);
        var rebuilt = OpenNameStep();
        _clock.Advance(TimeSpan.FromSeconds(1));
        host.Tick();

        var row = rebuilt.Children[1];
        Assert.Equal(ActionRow, row.Name);
        Assert.Equal("Filled from Álex Sørensen.", row.Children[1].Text);
        Assert.False(first.Find(ActionRow)!.IsAttached);
    }

    [Fact]
    public void Tick_LooksAtTheScreenAboutFourTimesASecond()
    {
        var content = OpenNameStep();
        using var host = Host();
        host.Tick();
        _ui.Remove(content.Find(ActionRow)!);

        _clock.Advance(TimeSpan.FromMilliseconds(249));
        host.Tick();
        Assert.Null(content.Find(ActionRow));

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        host.Tick();
        Assert.NotNull(content.Find(ActionRow));
    }

    [Fact]
    public void ClickingTheAction_OpensOneSelector()
    {
        var content = OpenNameStep();
        using var host = Host();
        host.Tick();
        var action = content.Button("Use Existing Person");

        action.Press();
        action.Press();

        var dialog = Assert.Single(_modalLayer.Children);
        Assert.Equal("fmrp-selector", dialog.Name);
        Assert.Single(_searches);
        Assert.Contains("Type at least two letters of a name to search the people in this career.", dialog.ShownTexts());
    }

    [Fact]
    public void ClickingTheAction_OnAnUnsupportedGame_ShowsWhy_AndSearchesNothing()
    {
        var content = OpenNameStep();
        _compatibility.Error = "Unsupported game build '27.3.0'.";
        using var host = Host();
        host.Tick();

        content.Button("Use Existing Person").Press();

        var dialog = Assert.Single(_modalLayer.Children);
        Assert.Equal(new[] { "Use Existing Person", "Unsupported game build '27.3.0'.", "Cancel" }, dialog.ShownTexts());
        Assert.Empty(_searches);

        dialog.Button("Cancel").Press();

        Assert.Empty(_modalLayer.Children);
        Assert.Equal(string.Empty, StatusOf(content));
    }

    [Fact]
    public void ClickingTheAction_WhenTheSelectorCannotBeOpened_SaysSo_AndTheNextClickWorks()
    {
        var content = OpenNameStep();
        _searchFailure = new InvalidOperationException("FM's search reference is unavailable.");
        using var host = Host();
        host.Tick();

        content.Button("Use Existing Person").Press();

        Assert.Empty(_modalLayer.Children);
        Assert.Equal(
            "The existing-person selector could not be opened: FM's search reference is unavailable.",
            StatusOf(content));

        _searchFailure = null;
        content.Button("Use Existing Person").Press();

        Assert.Single(_modalLayer.Children);
    }

    [Fact]
    public void ClickingTheAction_WhenTheSelectorCanBeNeitherDrawnNorRemoved_StillLetsTheNextClickOpenOne()
    {
        var content = OpenNameStep();
        using var host = Host();
        host.Tick();
        _ui.Failures["SetDisplayed"] = new InvalidOperationException("The game refused the draw.");
        _ui.Failures["Remove"] = new InvalidOperationException("The game refused the removal.");

        content.Button("Use Existing Person").Press();

        Assert.Equal("The existing-person selector could not be opened: The game refused the draw.", StatusOf(content));

        _ui.Failures.Clear();
        content.Button("Use Existing Person").Press();

        Assert.Equal(2, _searches.Count);
        Assert.Contains(_modalLayer.Children, dialog => dialog.ShownButtons().Any(button => button.Label == "Cancel"));
    }

    [Fact]
    public void SelectorWhoseDialogFmTookDown_IsClosed_SoTheActionWorksAgain()
    {
        var content = OpenNameStep();
        using var host = Host();
        host.Tick();
        content.Button("Use Existing Person").Press();

        // FM clears its modal layer, and the dialog goes with it.
        _ui.Remove(Assert.Single(_modalLayer.Children));
        _clock.Advance(TimeSpan.FromSeconds(1));
        host.Tick();

        Assert.True(_searches[0].Disposed);

        content.Button("Use Existing Person").Press();

        Assert.Single(_modalLayer.Children);
        Assert.Equal(2, _searches.Count);
        Assert.Empty(_fm.Applied);
    }

    [Fact]
    public void ConfirmingAPerson_WhenTheStatusLineCannotBeWritten_StillAppliesThem_AndTellsIt()
    {
        var content = OpenNameStep();
        using var host = Host();
        host.Tick();
        content.Button("Use Existing Person").Press();
        var dialog = OpenPreviewOfAlex();

        dialog.Button("Confirm").Press();
        _ui.Failures["SetText"] = new InvalidOperationException("The game refused the text.");
        Assert.Throws<InvalidOperationException>(() => _dispatcher.Pump());
        _lifecycle.Tick();

        Assert.Single(_fm.Applied);
        Assert.Equal("Applying Álex Sørensen…", _shown[0]);
    }

    [Fact]
    public void ConfirmingAPerson_AppliesThem_AndSaysWhatIsLeftToTheUser()
    {
        var worker = new QueuedRunner();
        var content = OpenNameStep();
        _profiles.Put(Alex with { Details = Alex.Details! with { DateOfBirth = "12.3.1990", SecondNationality = "España", IsFemale = false } });
        using var host = Host(worker);
        host.Tick();

        SelectAlex(content, worker);

        Assert.Empty(_modalLayer.Children);
        Assert.Equal("Applying Álex Sørensen…", StatusOf(content));
        Assert.Empty(_fm.Applied);

        worker.RunAll();
        _dispatcher.Pump();

        Assert.Equal(
            "Filled from Álex Sørensen. Pick Nationality, Second nationality and City of birth yourself, "
            + "review the rest, and continue as usual.",
            StatusOf(content));
        var applied = Assert.Single(_fm.Applied);
        Assert.Equal(1001, applied.Person.Identity.Uid);
        Assert.Equal("Álex", applied.Plan.FirstName);
        Assert.Equal(OperationState.IdentityPending, _journal.Journal.Read().Record!.State);
        Assert.True(_searches[0].Disposed);
    }

    [Theory]
    [InlineData(
        new PersonaField[0],
        "Filled from Álex Sørensen. Pick Nationality and City of birth yourself, review the rest, and continue as usual.")]
    [InlineData(
        new[] { PersonaField.Pronouns },
        "Filled from Álex Sørensen. Pick Pronouns, Nationality and City of birth yourself, review the rest, and continue as usual.")]
    [InlineData(
        new[] { PersonaField.DateOfBirth, PersonaField.Pronouns },
        "Filled from Álex Sørensen. Pick Pronouns, Date of birth, Nationality and City of birth yourself, "
        + "review the rest, and continue as usual.")]
    public void ConfirmingAPerson_NamesWhatThePlanLeavesToTheUser_AndWhatFmRefused(PersonaField[] refused, string expected)
    {
        var content = OpenNameStep();
        _profiles.Put(Alex with { Details = Alex.Details! with { DateOfBirth = "12.3.1990", IsFemale = true } });
        _fm.ApplyResult = PersonaApplyResult.Applied(refused);
        using var host = Host();
        host.Tick();

        SelectAlex(content);

        Assert.Equal(expected, StatusOf(content));
    }

    [Fact]
    public void ApplyThatFmRefuses_ShowsTheError_AndLeavesNothingPending()
    {
        var content = OpenNameStep();
        _fm.ApplyResult = PersonaApplyResult.Failed(
            "FM did not take the selected names: The second-name box was not found. The name fields hold what they held before.",
            formUnchanged: true);
        using var host = Host();
        host.Tick();

        SelectAlex(content);

        Assert.Equal(
            "FM did not take the selected names: The second-name box was not found. The name fields hold what they held before.",
            StatusOf(content));
        Assert.Equal(JournalReadStatus.Missing, _journal.Journal.Read().Status);
    }

    [Fact]
    public void ApplyThatIsRejected_ShowsWhy()
    {
        var content = OpenNameStep();
        using var host = Host();
        host.Tick();
        content.Button("Use Existing Person").Press();
        var dialog = OpenPreviewOfAlex();
        _compatibility.Error = "Unsupported game build '27.3.0'.";

        dialog.Button("Confirm").Press();
        _dispatcher.Pump();
        ApplyWhatWasHandedOver();

        Assert.Equal("Unsupported game build '27.3.0'.", StatusOf(content));
        Assert.Empty(_fm.Applied);
    }

    [Fact]
    public void ApplyThatThrows_ShowsTheError()
    {
        var content = OpenNameStep();
        _fm.BeforeApply = () => throw new TimeoutException("The main-thread dispatch did not complete before the timeout.");
        using var host = Host();
        host.Tick();

        SelectAlex(content);

        Assert.Equal(
            "The selection could not be applied: The main-thread dispatch did not complete before the timeout.",
            StatusOf(content));
    }

    [Fact]
    public void CancellingTheSelector_ClearsTheStatus_AndAppliesNothing()
    {
        var content = OpenNameStep();
        using var host = Host();
        host.Tick();
        host.ShowStatus("Filled from Mia O'Neil.");

        content.Button("Use Existing Person").Press();
        Assert.Single(_modalLayer.Children).Button("Cancel").Press();
        _dispatcher.Pump();

        Assert.Equal(string.Empty, StatusOf(content));
        Assert.Empty(_fm.Applied);
        Assert.Equal(JournalReadStatus.Missing, _journal.Journal.Read().Status);

        content.Button("Use Existing Person").Press();

        Assert.Single(_modalLayer.Children);
        Assert.Equal(2, _searches.Count);
    }

    [Fact]
    public void ShowStatus_WhileTheActionIsOnScreen_WritesItNextToTheAction_AndShowsNoNotice()
    {
        var content = OpenNameStep();
        using var host = Host();
        host.Tick();

        host.ShowStatus("Manager creation was cancelled; the original person is unchanged.");

        Assert.Equal("Manager creation was cancelled; the original person is unchanged.", StatusOf(content));
        Assert.Empty(_modalLayer.Children);
    }

    [Fact]
    public void ShowStatus_WithoutTheNameStep_ShowsANoticeOnFmsModalLayer_BuiltFromFmsClasses()
    {
        using var host = Host();
        host.Tick();

        host.ShowStatus(VerifiedStatus);

        var backdrop = Assert.Single(_modalLayer.Children);
        Assert.Equal(Notice, backdrop.Name);
        Assert.Equal(new[] { "sipopup-container" }, backdrop.Classes);
        Assert.True(backdrop.FillsParent);
        var card = Assert.Single(backdrop.Children);
        Assert.Contains("notifications-modal-dialog-default-default", card.Classes);
        Assert.Equal(new[] { "Existing person", VerifiedStatus, "OK" }, card.ShownTexts());
        Assert.Contains("heading-md", card.Children[0].Classes);
        Assert.Equal(new[] { "body-md", "global-text-primary" }, card.Children[1].Classes.Take(2));
        var ok = Assert.Single(card.ShownButtons());
        Assert.Contains("buttons-button-primary-default", ok.Classes);
        Assert.Same(ok, _ui.Focused);
        Assert.Equal(new[] { VerifiedStatus }, _shown);
    }

    [Fact]
    public void Notice_ShowsFmsModalLayer_WhichFmKeepsHidden_AndHidesItAgainWhenItCloses()
    {
        using var host = Host();
        host.Tick();

        host.ShowStatus(VerifiedStatus);

        var backdrop = Assert.Single(_modalLayer.Children);
        Assert.True(_modalLayer.Displayed);
        Assert.True(backdrop.IsShown);

        Assert.Single(backdrop.Children).Button("OK").Press();

        Assert.Empty(_modalLayer.Children);
        Assert.False(_modalLayer.Displayed);
    }

    [Fact]
    public void Selector_ShowsFmsModalLayer_WhichFmKeepsHidden_AndHidesItAgainWhenItCloses()
    {
        var content = OpenNameStep();
        using var host = Host();
        host.Tick();

        content.Button("Use Existing Person").Press();

        Assert.True(_modalLayer.Displayed);
        Assert.True(Assert.Single(_modalLayer.Children).IsShown);

        Assert.Single(Assert.Single(_modalLayer.Children).Children).Button("Cancel").Press();

        Assert.Empty(_modalLayer.Children);
        Assert.False(_modalLayer.Displayed);
    }

    [Fact]
    public void ShowStatus_AfterTheNameStepWasLeft_ShowsTheNotice_BecauseItsStatusLineIsGone()
    {
        var content = OpenNameStep();
        using var host = Host();
        host.Tick();
        var statusLine = content.Find(ActionRow)!.Children[1];

        // FM takes the step down once manager creation is left; the outcome arrives afterwards.
        _ui.Remove(content.Parent!);
        host.ShowStatus(VerifiedStatus);

        Assert.Equal(VerifiedStatus, NoticeText());
        Assert.Equal(string.Empty, statusLine.Text);
    }

    [Fact]
    public void ShowStatus_WhileANoticeIsOpen_ReplacesItsText()
    {
        using var host = Host();

        host.ShowStatus("Manager creation was cancelled; no existing-person operation is pending.");
        host.ShowStatus(VerifiedStatus);

        Assert.Single(_modalLayer.Children);
        Assert.Equal(VerifiedStatus, NoticeText());
        Assert.Equal(2, _shown.Count);
    }

    [Fact]
    public void ShowStatus_ThatSaysNothing_ShowsNoNotice_AndLeavesAnOpenOneAlone()
    {
        using var host = Host();

        host.ShowStatus(string.Empty);
        Assert.Empty(_modalLayer.Children);

        host.ShowStatus(VerifiedStatus);
        host.ShowStatus(string.Empty);

        Assert.Equal(VerifiedStatus, NoticeText());
        Assert.Equal(new[] { VerifiedStatus }, _shown);
    }

    [Fact]
    public void Notice_IsClosedByItsButton_AndTheNextStatusOpensANewOne()
    {
        using var host = Host();
        host.ShowStatus(VerifiedStatus);

        Assert.Single(_modalLayer.Children).Button("OK").Press();

        Assert.Empty(_modalLayer.Children);

        host.ShowStatus("Manager creation was cancelled; no existing-person operation is pending.");

        Assert.Equal("Manager creation was cancelled; no existing-person operation is pending.", NoticeText());
    }

    [Theory]
    [InlineData("Return")]
    [InlineData("KeypadEnter")]
    [InlineData("Space")]
    [InlineData("Escape")]
    public void Notice_IsClosedByEnterSpaceAndEscape(string key)
    {
        using var host = Host();
        host.ShowStatus(VerifiedStatus);

        var handled = FakeFmUi.PressKey(_ui.Focused!, key);

        Assert.True(handled);
        Assert.Empty(_modalLayer.Children);
    }

    [Fact]
    public void Notice_LeavesOtherKeysAlone()
    {
        using var host = Host();
        host.ShowStatus(VerifiedStatus);

        Assert.False(FakeFmUi.PressKey(_ui.Focused!, "Tab"));
        Assert.Single(_modalLayer.Children);
    }

    [Fact]
    public void Notice_ThatFmTookDown_IsNotWrittenTo_TheNextStatusOpensANewOne()
    {
        using var host = Host();
        host.ShowStatus(VerifiedStatus);
        var takenDown = Assert.Single(_modalLayer.Children);
        _ui.Remove(takenDown);

        host.ShowStatus("Manager creation was cancelled; no existing-person operation is pending.");

        var shown = Assert.Single(_modalLayer.Children);
        Assert.NotSame(takenDown, shown);
        Assert.Equal("Manager creation was cancelled; no existing-person operation is pending.", NoticeText());
    }

    [Fact]
    public void Notice_GoesOnTheModalLayerOfTheDocumentThatShowedTheNameStep()
    {
        var otherModalLayer = new FakeElement(FakeKind.Element) { Name = "ModalDialog" };
        _ui.OtherDocuments.Add(new FakeElement(FakeKind.Element) { IsDocumentRoot = true }.Add(otherModalLayer));
        var content = OpenNameStep();
        using var host = Host();
        host.Tick();
        _ui.Remove(content.Parent!);

        host.ShowStatus(VerifiedStatus);

        Assert.Empty(otherModalLayer.Children);
        Assert.Single(_modalLayer.Children);
    }

    [Fact]
    public void Notice_WhenNoNameStepWasSeen_GoesOnTheFirstDocumentThatHasAModalLayer()
    {
        var otherModalLayer = new FakeElement(FakeKind.Element) { Name = "ModalDialog" };
        _ui.OtherDocuments.Add(new FakeElement(FakeKind.Element) { IsDocumentRoot = true });
        _ui.OtherDocuments.Add(new FakeElement(FakeKind.Element) { IsDocumentRoot = true }.Add(otherModalLayer));
        using var host = Host();

        host.ShowStatus(VerifiedStatus);

        Assert.Single(otherModalLayer.Children);
        Assert.Empty(_modalLayer.Children);
    }

    [Fact]
    public void Notice_WithoutAModalLayerAnywhere_IsNotDrawn_AndTheStatusIsStillTold()
    {
        _ui.Remove(_modalLayer);
        using var host = Host();

        host.ShowStatus(VerifiedStatus);

        Assert.Null(_ui.Root!.Find(Notice));
        Assert.Equal(new[] { VerifiedStatus }, _shown);
    }

    [Fact]
    public void ForgetStatus_WhenAnotherGameIsCreatedOrLoaded_KeepsTheLastCareersOutcomeOutOfTheNextNameStep()
    {
        var first = OpenNameStep();
        using var host = Host();
        host.Tick();
        host.ShowStatus("Filled from Álex Sørensen.");

        host.ForgetStatus();
        _ui.Remove(first.Parent!);
        var next = OpenNameStep();
        _clock.Advance(TimeSpan.FromSeconds(1));
        host.Tick();

        Assert.Equal(string.Empty, StatusOf(next));
    }

    [Fact]
    public void SelectorOpened_TellsWhereTheSelectorWasPut_AndHowLargeItIsOnScreen_SoALiveRunCanBeReadFromTheLog()
    {
        var content = OpenNameStep();
        using var host = Host();
        var opened = new List<string>();
        host.SelectorOpened += opened.Add;
        host.Tick();

        content.Button("Use Existing Person").Press();
        content.Button("Use Existing Person").Press();

        // Measured at the next look, once FM has laid the dialog out.
        Assert.Empty(opened);
        _clock.Advance(TimeSpan.FromSeconds(1));
        host.Tick();
        _clock.Advance(TimeSpan.FromSeconds(1));
        host.Tick();

        Assert.Equal(
            new[] { "The existing-person selector was opened on FM's modal layer and covers 1920×1080 pixels." },
            opened);
    }

    [Fact]
    public void SelectorOpened_SaysWhenTheDocumentHasNoModalLayer()
    {
        _ui.Remove(_modalLayer);
        var content = OpenNameStep();
        using var host = Host();
        var opened = new List<string>();
        host.SelectorOpened += opened.Add;
        host.Tick();

        content.Button("Use Existing Person").Press();
        _clock.Advance(TimeSpan.FromSeconds(1));
        host.Tick();

        Assert.Equal(
            new[]
            {
                "The existing-person selector was opened on the document itself, which has no modal layer, "
                + "and covers 1920×1080 pixels.",
            },
            opened);
    }

    [Fact]
    public void SelectorOpened_SaysWhenTheDialogTakesNoSpaceOnScreen_BecauseThenNobodySeesIt()
    {
        var content = OpenNameStep();
        using var host = Host();
        var opened = new List<string>();
        host.SelectorOpened += opened.Add;
        host.Tick();
        content.Button("Use Existing Person").Press();

        // Something of FM's takes the layer out of the layout again.
        _modalLayer.Displayed = false;
        _clock.Advance(TimeSpan.FromSeconds(1));
        host.Tick();

        Assert.Equal(
            new[]
            {
                "The existing-person selector was opened on FM's modal layer and covers 0×0 pixels: "
                + "it is not visible.",
            },
            opened);
    }

    [Fact]
    public void SelectorOpened_WhenTheSizeCannotBeRead_StillTellsWhereItWasPut()
    {
        var content = OpenNameStep();
        using var host = Host();
        var opened = new List<string>();
        host.SelectorOpened += opened.Add;
        host.Tick();
        content.Button("Use Existing Person").Press();

        _ui.Failures["SizeOnScreen"] = new InvalidOperationException("The game refused the measurement.");
        _clock.Advance(TimeSpan.FromSeconds(1));
        host.Tick();

        Assert.Equal(
            new[]
            {
                "The existing-person selector was opened on FM's modal layer; "
                + "its size could not be read: The game refused the measurement.",
            },
            opened);
        Assert.Empty(_shown);
    }

    [Fact]
    public void SelectorOpened_IsNotToldForASelectorThatWasClosedBeforeItWasMeasured()
    {
        var content = OpenNameStep();
        using var host = Host();
        var opened = new List<string>();
        host.SelectorOpened += opened.Add;
        host.Tick();
        content.Button("Use Existing Person").Press();

        Assert.Single(Assert.Single(_modalLayer.Children).Children).Button("Cancel").Press();
        _clock.Advance(TimeSpan.FromSeconds(1));
        host.Tick();

        Assert.Equal(new[] { "The existing-person selector was opened on FM's modal layer and closed before it was measured." }, opened);
    }

    [Fact]
    public void StatusShown_TellsEveryStatusThatSaysSomething_SoItCanBeLogged()
    {
        var content = OpenNameStep();
        using var host = Host();
        host.Tick();

        SelectAlex(content);
        content.Button("Use Existing Person").Press();
        Assert.Single(_modalLayer.Children).Button("Cancel").Press();
        host.ShowStatus("Manager identity verified. The operation is ready for history transfer.");

        Assert.Equal(
            new[]
            {
                "Applying Álex Sørensen…",
                "Filled from Álex Sørensen. Pick Pronouns, Date of birth, Nationality and City of birth yourself, "
                + "review the rest, and continue as usual.",
                "Manager identity verified. The operation is ready for history transfer.",
            },
            _shown);
    }

    [Fact]
    public void Dispose_RemovesTheActionAndAnOpenSelector_AndAttachesNothingAgain()
    {
        var content = OpenNameStep();
        var host = Host();
        host.Tick();
        content.Button("Use Existing Person").Press();

        host.Dispose();
        _clock.Advance(TimeSpan.FromSeconds(1));
        host.Tick();
        host.ShowStatus("Too late.");

        Assert.Null(content.Find(ActionRow));
        Assert.Empty(_modalLayer.Children);
        Assert.True(_searches[0].Disposed);
    }

    [Fact]
    public void Dispose_RemovesAnOpenNotice_AndShowsNoneAfterwards()
    {
        var host = Host();
        host.ShowStatus(VerifiedStatus);

        host.Dispose();
        host.ShowStatus("Too late.");

        Assert.Empty(_modalLayer.Children);
        Assert.Equal(new[] { VerifiedStatus }, _shown);
    }

    [Fact]
    public void Dispose_WhileASelectionIsBeingApplied_ShowsNothingAfterwards()
    {
        var worker = new QueuedRunner();
        var content = OpenNameStep();
        var host = Host(worker);
        host.Tick();
        SelectAlex(content, worker);
        var status = content.Find(ActionRow)!.Children[1];

        host.Dispose();
        worker.RunAll();
        _dispatcher.Pump();

        // The apply was the lifecycle's by then and ran; what it told reached a host that is gone.
        Assert.Single(_fm.Applied);
        Assert.Equal("Applying Álex Sørensen…", status.Text);
        Assert.Equal(new[] { "Applying Álex Sørensen…" }, _shown);
    }

    private ManagerCreationUiHost Host(IBackgroundRunner? worker = null)
    {
        var host = NewHost(worker);
        host.StatusShown += _shown.Add;
        return host;
    }

    /// <summary>A host that hands its selections to a lifecycle, which applies them as in the plugin.</summary>
    private ManagerCreationUiHost NewHost(IBackgroundRunner? worker)
    {
        worker ??= new InlineRunner();
        _lifecycle = new SelectionLifecycle(
            new ExistingPersonIdentityCreation(_profiles, _fm, _journal.Journal, compatibility: _compatibility),
            worker,
            _dispatcher,
            _clock.Read,
            report: _ => { },
            gameReplaced: () => { });
        return new ManagerCreationUiHost(
            _ui,
            _profiles,
            () =>
            {
                if (_searchFailure is not null)
                {
                    throw _searchFailure;
                }

                var search = new FakePersonSearchPort();
                search.Answer("al", Alex);
                _searches.Add(search);
                return search;
            },
            _lifecycle.Apply,
            _compatibility,
            worker,
            _dispatcher,
            _clock.Read);
    }

    /// <summary>Builds the Name step as FM lays it out and returns its Content element.</summary>
    private FakeElement OpenNameStep(bool header = true)
    {
        var content = new FakeElement(FakeKind.Element) { Name = "Content" };
        if (header)
        {
            content.Add(new FakeElement(FakeKind.Element) { Name = "Header" });
        }

        content.Add(new FakeElement(FakeKind.Element) { Name = "step1-frame" }
            .Add(new FakeElement(FakeKind.Element) { Name = "first-name" }
                .Add(new FakeElement(FakeKind.Element) { Name = "first-name-template" }
                    .Add(new FakeElement(FakeKind.Element) { Name = "Box" }))));
        _ui.Root!.Add(new FakeElement(FakeKind.Element) { Name = "NameStep" }.Add(content));
        return content;
    }

    /// <summary>
    /// Opens the selector and takes Álex through search, preview and confirmation. The apply the
    /// host then hands over is started; a worker that queues holds it until the test runs it.
    /// </summary>
    private void SelectAlex(FakeElement content, QueuedRunner? worker = null)
    {
        content.Button("Use Existing Person").Press();
        var dialog = OpenPreviewOfAlex(worker);
        dialog.Button("Confirm").Press();
        worker?.RunNext();
        _dispatcher.Pump();
        ApplyWhatWasHandedOver();
    }

    /// <summary>The game tick after a confirmation: the lifecycle starts the apply, and what it tells arrives.</summary>
    private void ApplyWhatWasHandedOver()
    {
        _lifecycle.Tick();
        _dispatcher.Pump();
    }

    private FakeElement OpenPreviewOfAlex(QueuedRunner? worker = null)
    {
        var dialog = Assert.Single(_modalLayer.Children);
        dialog.Find("fmrp-selector-search")!.Type("al");
        worker?.RunAll();
        _dispatcher.Pump();
        dialog.Find("fmrp-selector-results")!.Children[0].Press();
        worker?.RunAll();
        _dispatcher.Pump();
        return dialog;
    }

    private static string StatusOf(FakeElement content) => content.Find(ActionRow)!.Children[1].Text;

    /// <summary>The text of the one notice on the modal layer.</summary>
    private string NoticeText() => Assert.Single(_modalLayer.Children).Children[0].Children[1].Text;
}
