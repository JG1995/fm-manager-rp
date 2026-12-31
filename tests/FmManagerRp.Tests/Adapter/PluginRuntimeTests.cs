using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using FmManagerRp.Adapter;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Adapter.UI;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter;

/// <summary>
/// How the plugin unloads. The runtime is put together from the parts it disposes, with the game
/// behind them scripted; composing it for a running game needs FM itself.
/// </summary>
public sealed class PluginRuntimeTests : IDisposable
{
    private const string ActionRow = "fmrp-existing-person-action";
    private const string Unloading = "The plugin is unloading; FM is not called any more.";

    // Far away: within a test only the unloading can end a wait for the game's thread.
    private readonly MainThreadDispatcher _dispatcher = new(TimeSpan.FromMinutes(5));
    private readonly FakeCareer _career = new();
    private readonly FakeFmUi _ui = new();
    private readonly ManualClock _clock = new();
    private readonly RecordingHost _host = new();
    private readonly SerialWorker _worker = new("test");
    private readonly PersonSearchService _search;
    private readonly ManagerCreationUiHost _uiHost;
    private readonly PluginRuntime _runtime;

    public PluginRuntimeTests()
    {
        _search = new PersonSearchService(_career.Interop, new PersonDirectory(), _clock.Read, _clock.Advance);
        _uiHost = new ManagerCreationUiHost(
            _ui,
            new FakePersonProfilePort(),
            () => _search,
            (_, _) => { },
            new FakeCompatibilityGuard(),
            _worker,
            _dispatcher,
            _clock.Read);
        _runtime = new PluginRuntime(_host, _dispatcher, _worker, _uiHost, _search, NoInteropTrace.Instance, "journal.json");
    }

    public void Dispose() => _runtime.Dispose();

    [Fact]
    public void Dispose_OnTheGamesThread_RemovesTheUi_ResetsFmsSearch_AndUnhooks()
    {
        var content = ShowTheActionAndOpenASearch();

        _runtime.Dispose();

        Assert.Null(content.Find(ActionRow));
        Assert.Equal(new[] { (SelectionContract.Search.ResetEvent, FakeCareer.Search) }, _career.Interop.Events);
        Assert.True(_career.Interop.Watches.Single().IsDisposed);
        Assert.Equal(1, _host.Disposals);
        Assert.Equal(Unloading, Assert.Throws<InvalidOperationException>(() => _dispatcher.Invoke(() => 0)).Message);
    }

    [Fact]
    public void Dispose_OnAnotherThread_LeavesTheUiAndFmAlone_AndStillUnhooks()
    {
        var content = ShowTheActionAndOpenASearch();

        var unloading = new Thread(_runtime.Dispose);
        unloading.Start();
        Assert.True(unloading.Join(TimeSpan.FromSeconds(10)));

        // FM's UI and its search can only be touched on FM's own thread.
        Assert.NotNull(content.Find(ActionRow));
        Assert.Empty(_career.Interop.Events);
        Assert.False(_career.Interop.Watches.Single().IsDisposed);
        Assert.Equal(1, _host.Disposals);
        Assert.Equal(Unloading, Assert.Throws<InvalidOperationException>(() => _dispatcher.Invoke(() => 0)).Message);
    }

    [Fact]
    public void Dispose_OnTheGamesThread_WhileTheWorkerWaitsForIt_DoesNotWait_AndTheWorkerLearnsWhy()
    {
        using var asking = new ManualResetEventSlim();
        Thread? workerThread = null;
        Exception? error = null;
        var ranLater = false;
        _worker.Run(() =>
        {
            workerThread = Thread.CurrentThread;
            try
            {
                asking.Set();
                _dispatcher.Invoke(() => 0);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        _worker.Run(() => ranLater = true);
        Assert.True(asking.Wait(TimeSpan.FromSeconds(10)));
        Thread.Sleep(50);

        // The game's thread is here, in Dispose, and so cannot tick: a wait for the worker would be
        // a wait for a tick that the wait itself holds up.
        var clock = Stopwatch.StartNew();
        _runtime.Dispose();
        var took = clock.Elapsed;

        Assert.True(took < TimeSpan.FromSeconds(3), $"Dispose took {took}.");
        Assert.True(workerThread!.Join(TimeSpan.FromSeconds(10)));
        Assert.Equal(Unloading, Assert.IsType<InvalidOperationException>(error).Message);
        Assert.False(ranLater);
    }

    [Fact]
    public void Dispose_StopsTheDispatcher_BeforeTheHookHostAbandonsItsReads()
    {
        // An operation whose read was abandoned goes on to its next call into FM, which must fail
        // at once and not wait.
        var stoppedByThen = false;
        _host.OnDispose = () =>
        {
            try
            {
                _dispatcher.Invoke(() => 0);
            }
            catch (InvalidOperationException)
            {
                stoppedByThen = true;
            }
        };

        _runtime.Dispose();

        Assert.True(stoppedByThen);
    }

    [Fact]
    public void Dispose_Twice_UnloadsOnce()
    {
        _runtime.Dispose();
        _runtime.Dispose();

        Assert.Equal(1, _host.Disposals);
    }

    /// <summary>Puts the action into the name step and lets FM answer a search, so there is something of each to leave behind.</summary>
    private FakeElement ShowTheActionAndOpenASearch()
    {
        var content = new FakeElement(FakeKind.Element) { Name = "Content" };
        content.Add(new FakeElement(FakeKind.Element) { Name = "first-name-template" });
        _ui.Root!.Add(content);
        _uiHost.Tick();
        Assert.NotNull(content.Find(ActionRow));

        _career.SearchFinds("ada");
        Assert.True(_search.Search("ada", CancellationToken.None).Succeeded);
        Assert.Empty(_career.Interop.Events);
        return content;
    }

    /// <summary>Stands for the hook host, which needs FM: it only records that it was disposed.</summary>
    private sealed class RecordingHost : IDisposable
    {
        public int Disposals { get; private set; }

        public Action? OnDispose { get; set; }

        public void Dispose()
        {
            Disposals++;
            OnDispose?.Invoke();
        }
    }
}
