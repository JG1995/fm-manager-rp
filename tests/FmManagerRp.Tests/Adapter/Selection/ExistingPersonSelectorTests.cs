using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class ExistingPersonSelectorTests
{
    [Fact]
    public void ManagerCreationAction_HasLabelAndOpensBrowseStateWithoutMutatingManager()
    {
        using var env = new SelectorEnvironment("search-candidates.json");

        var controller = env.Selector.Open(env.View);

        Assert.False(string.IsNullOrWhiteSpace(ExistingPersonSelector.EntryActionLabel));
        Assert.Contains("Existing Person", ExistingPersonSelector.EntryActionLabel, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ExistingPersonSelector.EntryActionLabel, env.Selector.ActionLabel);
        var snapshot = Assert.Single(env.View.Snapshots);
        Assert.Equal(SelectorMode.Browse, snapshot.Mode);
        Assert.Null(snapshot.Error);
        Assert.Equal(new[] { 1001, 1002, 1003, 1007, 1008, 1011 }, snapshot.Results.Select(item => item.Uid));
        env.AssertManagerUnchanged();
        Assert.False(controller.IsClosed);
    }

    [Fact]
    public void Open_ExcludesGeneratedNewgenHumanManagedAndUnreadableWithReasonsAvailable()
    {
        using var env = new SelectorEnvironment("search-candidates.json");

        var controller = env.Selector.Open(env.View);

        var snapshot = controller.Snapshot;
        var excluded = snapshot.Excluded;
        Assert.Contains(excluded, item => item.Uid == 1004 && item.Reason.Contains("generated", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(excluded, item => item.Uid == 1005 && item.Reason.Contains("newgen", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(excluded, item => item.Uid == 1006 && item.Reason.Contains("human-managed", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(excluded, item => item.Uid == 1009 && item.Reason.Contains("Surname", StringComparison.Ordinal));
        Assert.Contains(excluded, item => item.Uid == 1010 && item.Reason.Contains("CareerStatsPerSeason", StringComparison.Ordinal));
        Assert.DoesNotContain(snapshot.Results, item => item.Uid is 1004 or 1005 or 1006 or 1009 or 1010);
    }

    [Fact]
    public void Open_SearchText_FiltersEligibleResultsAndPreservesUnicode()
    {
        using var env = new SelectorEnvironment("search-candidates.json");
        var controller = env.Selector.Open(env.View);

        controller.SetSearchText("álex");

        var snapshot = controller.Snapshot;
        Assert.Equal(SelectorMode.Results, snapshot.Mode);
        Assert.Equal(new[] { 1001, 1008 }, snapshot.Results.Select(item => item.Uid));
        Assert.Equal(new PersonIdentity(1001, "Álex", "Sørensen", "Álex", 1), snapshot.Results[0].Person.Identity);

        controller.SetSearchText("ÖBERG");
        Assert.Equal(new[] { 1011 }, controller.Snapshot.Results.Select(item => item.Uid));
        Assert.Equal(new PersonIdentity(1011, "Åsa", "Öberg", "Åsa", 1), controller.Snapshot.Results[0].Person.Identity);
    }

    [Fact]
    public void Open_BlankNoResultAndUnreadableStatesAreDistinct()
    {
        using var env = new SelectorEnvironment("search-candidates.json");
        var controller = env.Selector.Open(env.View);

        var blank = controller.Snapshot;
        Assert.Equal(SelectorMode.Browse, blank.Mode);
        Assert.Null(blank.Error);

        controller.SetSearchText("no such person");
        var noResults = controller.Snapshot;
        Assert.Equal(SelectorMode.NoResults, noResults.Mode);
        Assert.Empty(noResults.Results);
        Assert.Null(noResults.Error);
        Assert.False(string.IsNullOrWhiteSpace(noResults.Message));

        controller.SetSearchText("Genny");
        var ineligibleOnly = controller.Snapshot;
        Assert.Equal(SelectorMode.NoResults, ineligibleOnly.Mode);
        Assert.Empty(ineligibleOnly.Results);
        Assert.Contains(ineligibleOnly.Excluded, item => item.Uid == 1004 && item.Reason.Contains("generated", StringComparison.OrdinalIgnoreCase));

        controller.SetSearchText("   ");
        Assert.Equal(SelectorMode.Browse, controller.Snapshot.Mode);
    }

    [Fact]
    public void Open_Preview_ShowsIdentityPlayingAndNonPlayingHistoryAndEmptyStates()
    {
        using var env = new SelectorEnvironment("search-candidates.json");
        var controller = env.Selector.Open(env.View);

        controller.SetSearchText("Mia");
        controller.HandleKey(SelectorInputKey.Enter);

        var emptyPreview = controller.Snapshot.Preview!;
        Assert.Equal(SelectorMode.Preview, controller.Snapshot.Mode);
        Assert.Equal(new PersonIdentity(1002, "Mia", "O'Neil", "Mia", 1), emptyPreview.Identity);
        Assert.True(emptyPreview.PlayingHistoryIsEmpty);
        Assert.True(emptyPreview.NonPlayingHistoryIsEmpty);
        Assert.Empty(emptyPreview.History.Playing);
        Assert.Empty(emptyPreview.History.NonPlaying);
        Assert.Null(controller.Snapshot.Error);

        controller.Execute(SelectorCommand.Back);
        controller.SetSearchText("若林");
        controller.HandleKey(SelectorInputKey.Enter);

        var staffPreview = controller.Snapshot.Preview!;
        Assert.Equal(new PersonIdentity(1003, "若林", "蓮", string.Empty, 1), staffPreview.Identity);
        Assert.True(staffPreview.PlayingHistoryIsEmpty);
        Assert.False(staffPreview.NonPlayingHistoryIsEmpty);
        Assert.Equal("Head of Youth", staffPreview.History.NonPlaying.Single().Role);
        Assert.Equal("Synthetic Athletic", staffPreview.History.NonPlaying.Single().Club);

        controller.Execute(SelectorCommand.Back);
        controller.SetSearchText("1007");
        controller.HandleKey(SelectorInputKey.Enter);

        var unicodePreview = controller.Snapshot.Preview!;
        Assert.False(unicodePreview.PlayingHistoryIsEmpty);
        Assert.Equal("Fútbol Ñandú", unicodePreview.History.Playing.Single().Club);
        Assert.Equal("Liga Única", unicodePreview.History.Playing.Single().Division);
    }

    [Fact]
    public void Open_AlreadyRetiredRealPerson_RemainsSelectable()
    {
        using var env = new SelectorEnvironment("search-candidates.json");
        var controller = env.Selector.Open(env.View);

        controller.SetSearchText("Retired");
        controller.HandleKey(SelectorInputKey.Enter);
        controller.HandleKey(SelectorInputKey.Enter);

        Assert.Equal(1, env.View.CloseCount);
        Assert.True(env.View.Result!.Confirmed);
        Assert.Equal(1007, env.View.Result.SelectedPerson!.Identity.Uid);
        Assert.True(env.View.Result.SelectedPerson.Traits!.IsRetired);
        env.AssertManagerUnchanged();
    }

    [Fact]
    public void Open_SameNameSelection_UsesUidNotName()
    {
        using var env = new SelectorEnvironment("search-candidates.json");
        var controller = env.Selector.Open(env.View);

        controller.SetSearchText("Álex");
        controller.HandleKey(SelectorInputKey.DownArrow);
        controller.HandleKey(SelectorInputKey.Enter);
        Assert.Equal(1008, controller.Snapshot.Preview!.Uid);
        controller.HandleKey(SelectorInputKey.Enter);

        Assert.Equal(1, env.View.CloseCount);
        Assert.True(env.View.Result!.Confirmed);
        Assert.Equal(1008, env.View.Result.SelectedPerson!.Identity.Uid);
        Assert.Equal(new PersonIdentity(1008, "Álex", "Sørensen", "Álex", 1), env.View.Result.SelectedPerson.Identity);
        env.AssertManagerUnchanged();
    }

    [Fact]
    public void Open_KeyboardOnlyJourney_CanFocusNavigatePreviewBackAndConfirm()
    {
        using var env = new SelectorEnvironment("search-candidates.json");
        var controller = env.Selector.Open(env.View);

        controller.SetSearchText("Åsa");
        controller.HandleKey(SelectorInputKey.Tab);
        Assert.Equal(SelectorFocus.ResultsList, controller.Snapshot.Focus);
        controller.HandleKey(SelectorInputKey.Tab);
        Assert.Equal(SelectorFocus.CancelAction, controller.Snapshot.Focus);
        controller.HandleKey(SelectorInputKey.Tab, shift: true);
        Assert.Equal(SelectorFocus.ResultsList, controller.Snapshot.Focus);
        controller.HandleKey(SelectorInputKey.Enter);
        Assert.Equal(SelectorFocus.PreviewConfirm, controller.Snapshot.Focus);
        controller.HandleKey(SelectorInputKey.Tab);
        Assert.Equal(SelectorFocus.PreviewBack, controller.Snapshot.Focus);
        controller.HandleKey(SelectorInputKey.Enter);
        Assert.Equal(SelectorMode.Results, controller.Snapshot.Mode);
        controller.HandleKey(SelectorInputKey.Enter);
        controller.HandleKey(SelectorInputKey.Enter);

        Assert.Equal(1, env.View.CloseCount);
        Assert.True(env.View.Result!.Confirmed);
        Assert.Equal(1011, env.View.Result.SelectedPerson!.Identity.Uid);
    }

    [Fact]
    public void Open_Cancel_ReturnsCancelledWithoutChanges()
    {
        using var env = new SelectorEnvironment("search-candidates.json");
        var controller = env.Selector.Open(env.View);
        controller.SetSearchText("Álex");
        controller.HandleKey(SelectorInputKey.Enter);

        controller.HandleKey(SelectorInputKey.Escape);

        Assert.Equal(1, env.View.CloseCount);
        Assert.False(env.View.Result!.Confirmed);
        Assert.Null(env.View.Result.SelectedPerson);
        env.AssertManagerUnchanged();
    }

    [Fact]
    public void Open_TabToCancelActionAndActivate_CancelsSelection()
    {
        using var env = new SelectorEnvironment("search-candidates.json");
        var controller = env.Selector.Open(env.View);

        controller.HandleKey(SelectorInputKey.Tab);
        controller.HandleKey(SelectorInputKey.Tab);
        Assert.Equal(SelectorFocus.CancelAction, controller.Snapshot.Focus);
        controller.HandleKey(SelectorInputKey.Enter);

        Assert.Equal(1, env.View.CloseCount);
        Assert.False(env.View.Result!.Confirmed);
        env.AssertManagerUnchanged();
    }

    [Fact]
    public void Open_StaleSelection_ConfirmationRejectedBeforeReturningSelection()
    {
        using var env = new SelectorEnvironment("search-candidates.json");
        var controller = env.Selector.Open(env.View);
        controller.SetSearchText("Álex");
        controller.HandleKey(SelectorInputKey.Enter);
        Assert.Equal(SelectorMode.Preview, controller.Snapshot.Mode);
        env.Interop.People.Remove(1001);

        controller.HandleKey(SelectorInputKey.Enter);

        Assert.Equal(0, env.View.CloseCount);
        Assert.Null(env.View.Result);
        Assert.Equal(SelectorMode.Preview, controller.Snapshot.Mode);
        Assert.Contains("live new-career source", controller.Snapshot.Error, StringComparison.OrdinalIgnoreCase);
        env.AssertManagerUnchanged();
        controller.HandleKey(SelectorInputKey.Escape);
        Assert.Equal(1, env.View.CloseCount);
        Assert.False(env.View.Result!.Confirmed);
    }

    [Fact]
    public void Open_ChangedSelection_ConfirmationRejectedBeforeReturningSelection()
    {
        using var env = new SelectorEnvironment("search-candidates.json");
        var controller = env.Selector.Open(env.View);
        controller.SetSearchText("Mia");
        controller.HandleKey(SelectorInputKey.Enter);
        env.Interop.People[1002]["Surname"] = InteropValue.FromString("Changed");

        controller.HandleKey(SelectorInputKey.Enter);

        Assert.Equal(0, env.View.CloseCount);
        Assert.Null(env.View.Result);
        Assert.Contains("changed", controller.Snapshot.Error, StringComparison.OrdinalIgnoreCase);
        env.AssertManagerUnchanged();
    }

    [Fact]
    public void Open_UnreadableLiveSource_ShowsCompatibilityErrorAndOffersCancel()
    {
        using var env = new SelectorEnvironment("search-candidates.json");
        env.Interop.SearchMembers.Remove("PersonList");

        var controller = env.Selector.Open(env.View);

        Assert.Equal(SelectorMode.Unavailable, controller.Snapshot.Mode);
        Assert.Empty(controller.Snapshot.Results);
        Assert.Contains("PersonList", controller.Snapshot.Error, StringComparison.Ordinal);
        controller.HandleKey(SelectorInputKey.Escape);
        Assert.Equal(1, env.View.CloseCount);
        Assert.False(env.View.Result!.Confirmed);
        env.AssertManagerUnchanged();
    }

    [Fact]
    public void Open_UnsupportedContractVersion_ShowsUnavailableStateBeforeMutation()
    {
        using var env = new SelectorEnvironment(
            "search-candidates.json",
            SelectionContractCatalog.Current with { Version = 999 });

        var controller = env.Selector.Open(env.View);

        Assert.Equal(SelectorMode.Unavailable, controller.Snapshot.Mode);
        Assert.Contains("version", controller.Snapshot.Error, StringComparison.OrdinalIgnoreCase);
        env.AssertManagerUnchanged();
    }

    [Fact]
    public void Open_FromWorkerThread_DispatchesEveryInteropCallToMainThread()
    {
        using var env = new SelectorEnvironment("search-candidates.json");
        var offMainThreadCalls = new List<string>();
        env.Interop.OnInteropCall = name =>
        {
            if (!env.Dispatcher.IsMainThread)
            {
                offMainThreadCalls.Add(name);
            }
        };
        var offMainThreadViewCalls = new List<string>();
        var viewCalls = new List<string>();
        env.View.OnCallback = name =>
        {
            viewCalls.Add(name);
            if (!env.Dispatcher.IsMainThread)
            {
                offMainThreadViewCalls.Add(name);
            }
        };
        Exception? error = null;
        ExistingPersonSelectorController? controller = null;
        var worker = new Thread(() =>
        {
            try
            {
                controller = env.Selector.Open(env.View);
                controller.SetSearchText("1002");
                controller.HandleKey(SelectorInputKey.Enter);
                controller.HandleKey(SelectorInputKey.Enter);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        worker.Start();
        var pumpUntil = DateTime.UtcNow.AddSeconds(5);
        while (worker.IsAlive && DateTime.UtcNow < pumpUntil)
        {
            env.Dispatcher.Pump();
            Thread.Sleep(1);
        }

        worker.Join(TimeSpan.FromSeconds(1));

        Assert.Null(error);
        Assert.False(worker.IsAlive);
        Assert.NotNull(controller);
        Assert.Equal(1, env.View.CloseCount);
        Assert.Equal(1002, env.View.Result!.SelectedPerson!.Identity.Uid);
        Assert.Empty(offMainThreadCalls);
        Assert.NotEmpty(viewCalls);
        Assert.Empty(offMainThreadViewCalls);
    }

    [Fact]
    public void Open_WithoutLiveRuntimeProbe_ReportsIncompatibilityWithoutReadingSource()
    {
        using var env = new SelectorEnvironment("search-candidates.json");
        var selector = new ExistingPersonSelector(env.Interop, env.Contract, env.Dispatcher);
        var view = new RecordingView();
        var calls = new List<string>();
        env.Interop.OnInteropCall = calls.Add;

        selector.Open(view);

        var snapshot = Assert.Single(view.Snapshots);
        Assert.Equal(SelectorMode.Unavailable, snapshot.Mode);
        Assert.Empty(snapshot.Results);
        Assert.Contains("not supported", snapshot.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(calls);
        env.AssertManagerUnchanged();
    }

    [Fact]
    public void Open_UnsupportedRuntimeBuild_ShowsIncompatibilityWithoutReadingSource()
    {
        var current = SelectionContractCatalog.Current;
        var probe = new DelegateSelectionRuntimeProbe(() =>
            SelectionContractCatalog.Resolve("27.9.9.9999999", current.Compatibility.RequiredInteropMembers.ToArray()));
        using var env = new SelectorEnvironment("search-candidates.json", runtimeProbe: probe);
        var calls = new List<string>();
        env.Interop.OnInteropCall = calls.Add;

        var controller = env.Selector.Open(env.View);

        Assert.Equal(SelectorMode.Unavailable, controller.Snapshot.Mode);
        Assert.Contains("build", controller.Snapshot.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(calls);
        controller.HandleKey(SelectorInputKey.Escape);
        Assert.Equal(1, env.View.CloseCount);
        Assert.False(env.View.Result!.Confirmed);
        env.AssertManagerUnchanged();
    }

    [Fact]
    public void Open_MissingRequiredInteropMemberRuntime_ShowsIncompatibilityWithoutReadingSource()
    {
        var current = SelectionContractCatalog.Current;
        var missing = current.Compatibility.RequiredInteropMembers.First();
        var members = current.Compatibility.RequiredInteropMembers
            .Where(member => !string.Equals(member, missing, StringComparison.Ordinal))
            .ToArray();
        var probe = new DelegateSelectionRuntimeProbe(() =>
            SelectionContractCatalog.Resolve(current.GameBuild, members));
        using var env = new SelectorEnvironment("search-candidates.json", runtimeProbe: probe);
        var calls = new List<string>();
        env.Interop.OnInteropCall = calls.Add;

        var controller = env.Selector.Open(env.View);

        Assert.Equal(SelectorMode.Unavailable, controller.Snapshot.Mode);
        Assert.Contains(missing, controller.Snapshot.Error, StringComparison.Ordinal);
        Assert.Empty(calls);
        env.AssertManagerUnchanged();
    }

    private sealed class SelectorEnvironment : IDisposable
    {
        private readonly string _directory;
        private readonly Dictionary<string, InteropValue> _managerPersonaBefore;

        public SelectorEnvironment(
            string fixture,
            SelectionContract? contract = null,
            ISelectionRuntimeProbe? runtimeProbe = null)
        {
            _directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "FmManagerRpTests", Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(_directory);
            Interop = SelectionFixtures.Load(fixture);
            Contract = contract ?? SelectionContractCatalog.Current;
            Dispatcher = new MainThreadDispatcher();
            var probe = runtimeProbe ?? new DelegateSelectionRuntimeProbe(
                () => SelectionContractResolution.Supported(Contract));
            Selector = new ExistingPersonSelector(
                Interop,
                Contract,
                Dispatcher,
                new SelectionCompatibility(probe));
            View = new RecordingView();
            _managerPersonaBefore = new Dictionary<string, InteropValue>(Interop.ManagerPersonaMembers, StringComparer.Ordinal);
        }

        public SyntheticSelectionInterop Interop { get; }

        public SelectionContract Contract { get; }

        public MainThreadDispatcher Dispatcher { get; }

        public ExistingPersonSelector Selector { get; }

        public RecordingView View { get; }

        public void AssertManagerUnchanged()
        {
            Assert.Equal(0, Interop.PersonaWriteCount);
            Assert.Equal(0, Interop.CommitCount);
            Assert.Equal(_managerPersonaBefore.Count, Interop.ManagerPersonaMembers.Count);
            foreach (var pair in _managerPersonaBefore)
            {
                Assert.Equal(pair.Value, Interop.ManagerPersonaMembers[pair.Key]);
            }
        }

        public void Dispose()
        {
            if (System.IO.Directory.Exists(_directory))
            {
                System.IO.Directory.Delete(_directory, recursive: true);
            }
        }
    }

    private sealed class RecordingView : IExistingPersonSelectorView
    {
        public List<SelectorSnapshot> Snapshots { get; } = new();

        public ExistingPersonSelectionResult? Result { get; private set; }

        public int CloseCount { get; private set; }

        public Action<string>? OnCallback { get; set; }

        public void Render(SelectorSnapshot snapshot)
        {
            OnCallback?.Invoke("Render");
            Snapshots.Add(snapshot);
        }

        public void Close(ExistingPersonSelectionResult result)
        {
            OnCallback?.Invoke("Close");
            Result = result;
            CloseCount++;
        }
    }
}
