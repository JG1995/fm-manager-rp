using System;
using System.Collections.Generic;
using System.Linq;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Adapter.UI;
using FmManagerRp.Core.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.UI;

public sealed class NativeExistingPersonSelectorViewTests
{
    [Fact]
    public void Render_BrowseNoResultsAndEmptyPreviewStatesUseVisibleLabelText()
    {
        var env = new ViewEnvironment();

        Assert.True(env.Ui.ContainsLabel("eligible real people"));
        Assert.False(env.Ui.FindButton("Confirm selection").Enabled);
        Assert.False(env.Ui.FindButton("Back to results").Enabled);

        env.Ui.SetTextField("no such person");
        Assert.True(env.Ui.ContainsLabel("No eligible real people match this search."));

        env.Ui.SetTextField("Mia");
        env.Ui.SendKey("Return");

        Assert.Equal(SelectorMode.Preview, env.Controller.Snapshot.Mode);
        Assert.True(env.Ui.ContainsLabel("UID 1002"));
        Assert.True(env.Ui.ContainsLabel("No playing history is recorded for this person."));
        Assert.True(env.Ui.ContainsLabel("No non-playing history is recorded for this person."));
        Assert.True(env.Ui.FindButton("Confirm selection").Enabled);
        Assert.True(env.Ui.FindButton("Back to results").Enabled);
    }

    [Fact]
    public void KeyboardHandling_ResultsFocusAndTabJourneyUpdateFocusAndCancel()
    {
        var env = new ViewEnvironment();
        env.Ui.SetTextField("Álex");

        env.Ui.SendKey("Tab");
        Assert.Equal(SelectorFocus.ResultsList, env.Controller.Snapshot.Focus);
        var firstFocus = Assert.IsType<FakeButton>(env.Ui.Focused);
        Assert.StartsWith("> ", firstFocus.text, StringComparison.Ordinal);

        env.Ui.SendKey("DownArrow");
        Assert.Equal(1, env.Controller.Snapshot.FocusedResultIndex);
        var secondFocus = Assert.IsType<FakeButton>(env.Ui.Focused);
        Assert.NotSame(firstFocus, secondFocus);
        Assert.StartsWith("> ", secondFocus.text, StringComparison.Ordinal);

        env.Ui.SendKey("UpArrow");
        Assert.Equal(0, env.Controller.Snapshot.FocusedResultIndex);
        var returnedFocus = Assert.IsType<FakeButton>(env.Ui.Focused);
        Assert.NotSame(secondFocus, returnedFocus);

        env.Ui.SendKey("Return");
        Assert.Equal(SelectorMode.Preview, env.Controller.Snapshot.Mode);
        env.Ui.SendKey("Tab");
        Assert.Equal(SelectorFocus.PreviewBack, env.Controller.Snapshot.Focus);
        Assert.Same(env.Ui.FindButton("Back to results"), env.Ui.Focused);

        env.Ui.SendKey("Return");
        Assert.Equal(SelectorMode.Results, env.Controller.Snapshot.Mode);
        env.Ui.SendKey("Tab");
        Assert.Equal(SelectorFocus.CancelAction, env.Controller.Snapshot.Focus);
        env.Ui.SendKey("Return");

        Assert.True(env.Controller.IsClosed);
        var result = Assert.Single(env.Results);
        Assert.False(result.Confirmed);
        Assert.Null(result.SelectedPerson);
    }

    [Fact]
    public void ConfirmButton_InPreview_ConfirmsEvenWhenKeyboardFocusIsOnBack()
    {
        var env = new ViewEnvironment();
        env.Ui.SetTextField("Åsa");
        env.Ui.SendKey("Return");
        env.Ui.SendKey("Tab");
        Assert.Equal(SelectorFocus.PreviewBack, env.Controller.Snapshot.Focus);
        Assert.Same(env.Ui.FindButton("Back to results"), env.Ui.Focused);

        env.Ui.FindButton("Confirm selection").Press();

        Assert.True(env.Controller.IsClosed);
        var result = Assert.Single(env.Results);
        Assert.True(result.Confirmed);
        Assert.Equal(1011, result.SelectedPerson!.Identity.Uid);
    }

    [Fact]
    public void BackButton_InPreview_ReturnsToResultsEvenWhenKeyboardFocusIsOnConfirm()
    {
        var env = new ViewEnvironment();
        env.Ui.SetTextField("Åsa");
        env.Ui.SendKey("Return");
        Assert.Equal(SelectorFocus.PreviewConfirm, env.Controller.Snapshot.Focus);

        env.Ui.FindButton("Back to results").Press();

        Assert.False(env.Controller.IsClosed);
        Assert.Equal(SelectorMode.Results, env.Controller.Snapshot.Mode);
        Assert.Empty(env.Results);
    }

    private sealed class ViewEnvironment
    {
        public ViewEnvironment()
        {
            var contract = SelectionContractCatalog.Current;
            var interop = SelectionFixtures.Load("search-candidates.json");
            var dispatcher = new MainThreadDispatcher();
            var compatibility = new SelectionCompatibility(
                new DelegateSelectionRuntimeProbe(() => SelectionContractResolution.Supported(contract)));
            var selector = new ExistingPersonSelector(interop, contract, dispatcher, compatibility);
            Ui = new FakeFmUi();
            View = new NativeExistingPersonSelectorView(Ui, Ui.Root, result => Results.Add(result));
            Controller = selector.Open(View);
            View.Controller = Controller;
        }

        public FakeFmUi Ui { get; }

        public NativeExistingPersonSelectorView View { get; }

        public ExistingPersonSelectorController Controller { get; }

        public List<ExistingPersonSelectionResult> Results { get; } = new();
    }
}
