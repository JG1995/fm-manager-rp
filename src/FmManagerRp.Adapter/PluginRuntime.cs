using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using BepInEx.Logging;
using FmManagerRp.Adapter.Fm;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Lifecycle;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Adapter.UI;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.Journal;

namespace FmManagerRp.Adapter;

/// <summary>What the plugin reads from BepInEx before it composes itself.</summary>
/// <param name="ConfigPath">BepInEx's configuration folder; the operation journal lives below it.</param>
/// <param name="BepInExRootPath">BepInEx's own folder; the interop trace is written there.</param>
/// <param name="TraceInterop">Whether to record the plugin's exchanges with FM.</param>
internal sealed record PluginSettings(string ConfigPath, string BepInExRootPath, bool TraceInterop);

/// <summary>
/// The plugin's object graph: the hook host, the live game port, the selection readers, the core
/// identity operation with its journal, the manager-creation host and the lifecycle. It owns every
/// hook and thread, so disposing it on FM's main thread leaves nothing of the plugin in the game.
/// </summary>
internal sealed class PluginRuntime : IDisposable
{
    public const string JournalFolder = "FmManagerRp";
    public const string JournalFileName = "identity-operation.json";
    public const string TraceFileName = "FmManagerRp.trace.log";

    private readonly IDisposable _host;
    private readonly MainThreadDispatcher _dispatcher;
    private readonly SerialWorker _worker;
    private readonly ManagerCreationUiHost _uiHost;
    private readonly PersonSearchService _search;
    private readonly IInteropTrace _trace;
    private bool _disposed;

    /// <param name="host">The hook host; disposing it unhooks the game and fails the reads that are pending.</param>
    internal PluginRuntime(
        IDisposable host,
        MainThreadDispatcher dispatcher,
        SerialWorker worker,
        ManagerCreationUiHost uiHost,
        PersonSearchService search,
        IInteropTrace trace,
        string journalPath)
    {
        _host = host;
        _dispatcher = dispatcher;
        _worker = worker;
        _uiHost = uiHost;
        _search = search;
        _trace = trace;
        JournalPath = journalPath;
    }

    public string JournalPath { get; }

    public bool IsTracing => _trace.Enabled;

    /// <summary>Hooks FM and composes the feature. Null, with the reason logged, when FM's UI or interop is unavailable.</summary>
    public static PluginRuntime? TryCreate(PluginSettings settings, ManualLogSource log)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(log);
        FmUiTypes uiTypes;
        try
        {
            uiTypes = FmUiTypes.Resolve();
        }
        catch (Exception exception)
        {
            log.LogWarning($"Existing-person selection is unavailable: FM's UI could not be bound: {GameFailure.Reason(exception)}");
            return null;
        }

        var host = FmInteropHost.TryInstall(log);
        if (host is null)
        {
            return null;
        }

        IInteropTrace trace = settings.TraceInterop
            ? new FileInteropTrace(Path.Combine(settings.BepInExRootPath, TraceFileName))
            : NoInteropTrace.Instance;
        var clock = Stopwatch.StartNew();
        var dispatcher = new MainThreadDispatcher();
        var worker = new SerialWorker(
            "FM Manager RP",
            exception => log.LogWarning($"An existing-person operation failed: {GameFailure.Reason(exception)}"));
        IGameInterop game = new LiveGameInterop(host, dispatcher);
        if (trace.Enabled)
        {
            game = new TracingGameInterop(game, trace);
        }

        var ui = new FmUi(uiTypes);
        var directory = new PersonDirectory();
        var personaSources = new PersonaSourceCache();
        var compatibility = new SelectionCompatibility(new LiveSelectionRuntimeProbe(host.Gateway, dispatcher));
        var search = new PersonSearchService(game, directory, () => clock.Elapsed);
        IPersonProfilePort profiles = new PersonProfileReader(game, directory, personaSources);
        if (trace.Enabled)
        {
            // A normal run asks FM for nothing it does not use; the probes are for the trace alone.
            profiles = new TraceProbingProfilePort(profiles, game, directory);
        }

        var currentManager = new CurrentManagerReader(game, directory);
        var creationPort = new LiveManagerCreationPort(
            game,
            new ManagerCreationScreen(ui, uiTypes),
            personaSources,
            dispatcher,
            currentManager.Read);
        var journalPath = Path.Combine(settings.ConfigPath, JournalFolder, JournalFileName);
        var journal = new OperationJournal(journalPath);
        var creation = new ExistingPersonIdentityCreation(profiles, creationPort, journal, null, compatibility);

        // The lifecycle reports to the host, and the host asks the lifecycle to apply a selection.
        // The lifecycle is built first and reaches the host through delegates that find it once it
        // exists: it reports nothing before its first tick, which is hooked below.
        ManagerCreationUiHost uiHost = null!;
        var lifecycle = new SelectionLifecycle(
            creation,
            worker,
            dispatcher,
            () => clock.Elapsed,
            report: status => uiHost.ShowStatus(status),
            gameReplaced: () =>
            {
                directory.Clear();
                personaSources.Clear();
                uiHost.ForgetStatus();
            });
        uiHost = new ManagerCreationUiHost(
            ui,
            profiles,
            () => search,
            lifecycle.Apply,
            compatibility,
            worker,
            dispatcher,
            () => clock.Elapsed);
        uiHost.StatusShown += status =>
        {
            log.LogInfo(status);
            trace.Write("STATUS " + status);
        };
        uiHost.SelectorOpened += where =>
        {
            log.LogInfo(where);
            trace.Write("SELECTOR " + where);
        };

        var bound = false;
        host.Ticked += () =>
        {
            if (!bound)
            {
                // The thread FM ticks on is the one FM must be called on.
                dispatcher.BindToCurrentThread();
                bound = true;
                lifecycle.Start();
            }

            dispatcher.Pump();
            uiHost.Tick();
            lifecycle.Tick();
        };
        host.EventSeen += lifecycle.OnEvent;
        if (trace.Enabled)
        {
            host.EventTraced += sent => trace.Write(
                "EVENT " + sent.Id.ToString(CultureInfo.InvariantCulture)
                + " to " + (sent.Target?.ToString() ?? "<none>")
                + " data " + InteropText.Describe(sent.Data));
        }

        return new PluginRuntime(host, dispatcher, worker, uiHost, search, trace, journalPath);
    }

    /// <summary>
    /// Unloads the plugin without waiting for anything: on FM's main thread a wait stops the tick
    /// that would end it, and the game freezes. What the worker is in the middle of is told that
    /// the plugin is unloading and is left to end on its own.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // FM is touched on its main thread only. From any other thread the UI and FM's search stay
        // as they are: they cannot be reached from here, and nothing may wait for the thread that can.
        if (_dispatcher.IsMainThread)
        {
            _uiHost.Dispose();
            _search.Dispose();
        }

        // No tick answers the worker from here on, so whatever it still asks of the main thread
        // must fail at once. That has to hold before the reads it waits for are abandoned, because
        // an operation whose read failed goes on to its next call.
        _dispatcher.Stop();
        _host.Dispose();
        _worker.Dispose();
        (_trace as IDisposable)?.Dispose();
    }
}
