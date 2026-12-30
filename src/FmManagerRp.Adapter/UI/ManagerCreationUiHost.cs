using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using FmManagerRp.Adapter.Fm;
using FmManagerRp.Adapter.Lifecycle;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.Selection;
using HarmonyLib;

namespace FmManagerRp.Adapter.UI;

/// <summary>
/// Binds the native existing-person selector to FM's manager-creation lifecycle. It adds the
/// "Use Existing Person" action to the manager-creation UI, applies confirmed selections through
/// the core coordinator, and hooks FM's own finalization, cancellation, save/load/Continue, and
/// main-thread pump so pending operations resume without direct structural writes.
/// </summary>
public sealed class ManagerCreationUiHost : IDisposable
{
    private static readonly object Gate = new();
    private static ManagerCreationUiHost? s_active;

    private readonly Harmony? _harmony;
    private readonly ExistingPersonSelector _selector;
    private readonly SelectionLifecycleCoordinator _coordinator;
    private readonly IMainThreadDispatcher _dispatcher;
    private readonly ManualLogSource _log;
    private readonly IFmUi _ui;
    private object? _root;
    private readonly object _actionOverlay;
    private readonly object _statusLabel;
    private NativeExistingPersonSelectorView? _activeView;
    private ExistingPersonSelectorController? _activeController;
    private object? _module;
    private bool _showingSelector;
    private bool _disposed;
    private bool _ticking;
    private bool _startupResumeDone;
    private int _startupResumeAttempts;

    internal ManagerCreationUiHost(
        Harmony? harmony,
        ExistingPersonSelector selector,
        SelectionLifecycleCoordinator coordinator,
        IMainThreadDispatcher dispatcher,
        ManualLogSource log,
        IFmUi ui)
    {
        _harmony = harmony;
        _selector = selector;
        _coordinator = coordinator;
        _dispatcher = dispatcher;
        _log = log;
        _ui = ui;
        _actionOverlay = _ui.CreateVisualElement();
        _ui.StyleEnum(_actionOverlay, "position", "Position", "Absolute");
        _ui.StyleLength(_actionOverlay, "left", 24);
        _ui.StyleLength(_actionOverlay, "top", 24);
        _ui.StyleLength(_actionOverlay, "width", 360);
        _ui.StyleEnum(_actionOverlay, "flexDirection", "FlexDirection", "Column");
        _statusLabel = _ui.CreateLabel(string.Empty);
        _ui.Add(_actionOverlay, _ui.CreateButton(ExistingPersonSelector.EntryActionLabel, OpenSelector));
        _ui.Add(_actionOverlay, _statusLabel);
    }

    public static ManagerCreationUiHost? TryCreate(
        Harmony harmony,
        ExistingPersonSelector selector,
        ExistingPersonIdentityCreation creation,
        OperationJournal journal,
        ISelectionLifecycleSignals signals,
        IMainThreadDispatcher dispatcher,
        ManualLogSource log) =>
        TryCreate(harmony, selector, creation, journal, signals, dispatcher, log, null, true);

    internal static ManagerCreationUiHost? TryCreate(
        Harmony? harmony,
        ExistingPersonSelector selector,
        ExistingPersonIdentityCreation creation,
        OperationJournal journal,
        ISelectionLifecycleSignals signals,
        IMainThreadDispatcher dispatcher,
        ManualLogSource log,
        Func<IFmUi?>? uiFactory,
        bool installHooks)
    {
        lock (Gate)
        {
            if (s_active is not null)
            {
                return s_active;
            }

            try
            {
                var ui = uiFactory is null ? FmUi.TryCreate() : uiFactory();
                if (ui is null)
                {
                    log.LogWarning("Existing-person selector UI is unavailable: UI Toolkit types were not found.");
                    return null;
                }

                var coordinator = new SelectionLifecycleCoordinator(
                    creation,
                    journal,
                    dispatcher,
                    message =>
                    {
                        lock (Gate)
                        {
                            s_active?.ShowStatus(message);
                        }

                        log.LogInfo(message);
                    },
                    signals);
                var host = new ManagerCreationUiHost(
                    harmony,
                    selector,
                    coordinator,
                    dispatcher,
                    log,
                    ui);
                if (installHooks)
                {
                    host.InstallHooks();
                }

                lock (Gate)
                {
                    s_active = host;
                }

                return host;
            }
            catch (Exception exception)
            {
                log.LogWarning($"Existing-person selector UI binding failed: {exception.Message}");
                return null;
            }
        }
    }

    public void ShowStatus(string message)
    {
        try
        {
            _ui.SetText(_statusLabel, message ?? string.Empty);
        }
        catch (Exception)
        {
            // A status label failure must not stop the lifecycle hook.
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        lock (Gate)
        {
            if (ReferenceEquals(s_active, this))
            {
                s_active = null;
            }
        }

        try
        {
            _ui.Remove(_actionOverlay);
        }
        catch (Exception)
        {
            // Best effort cleanup.
        }
    }

    private void InstallHooks()
    {
        if (_harmony is null)
        {
            return;
        }

        Patch(_harmony, "FM.GamePlugin", "FM.GamePlugin.GameInteropSubsystem", "ProcessReplies", postfix: nameof(OnProcessReplies));
        Patch(_harmony, "FM.GamePlugin", "FM.GamePlugin.GameInteropSubsystem", "SendEvent", prefix: nameof(OnSendEvent));
        Patch(_harmony, "FM.UI", "FM.UI.ManagerPersonaModule", "Start", postfix: nameof(OnManagerCreationOpened));
        Patch(_harmony, "FM.UI", "FM.UI.ManagerPersonaModule", "OnDestroy", postfix: nameof(OnManagerCreationClosed));
    }

    private void Patch(Harmony harmony, string assembly, string typeName, string methodName, string? prefix = null, string? postfix = null)
    {
        var type = FmReflection.TryFind(assembly, typeName);
        if (type is null)
        {
            _log.LogWarning($"Hook skipped: {typeName}.{methodName} does not exist in this game build.");
            return;
        }

        var target = AccessTools.Method(type, methodName);
        if (target is null)
        {
            _log.LogWarning($"Hook skipped: {typeName}.{methodName} does not exist in this game build.");
            return;
        }

        var prefixMethod = prefix is null ? null : new HarmonyMethod(typeof(Hooks).GetMethod(prefix, BindingFlags.Static | BindingFlags.NonPublic));
        var postfixMethod = postfix is null ? null : new HarmonyMethod(typeof(Hooks).GetMethod(postfix, BindingFlags.Static | BindingFlags.NonPublic));
        try
        {
            harmony.Patch(target, prefix: prefixMethod, postfix: postfixMethod);
        }
        catch (Exception exception)
        {
            _log.LogWarning($"Hook skipped: {typeName}.{methodName} could not be patched: {exception.Message}");
        }
    }

    private void OpenSelector()
    {
        if (_disposed || _showingSelector)
        {
            return;
        }

        _coordinator.BeginManagerCreationLifecycle();
        try
        {
            var root = _root ?? _ui.FindRootVisualElement();
            if (root is null)
            {
                ShowStatus("Existing-person selector is unavailable: the manager-creation UI root was not found.");
                return;
            }

            _root = root;
            var view = new NativeExistingPersonSelectorView(
                _ui,
                root,
                OnSelectorClosed);
            var controller = _selector.Open(view);
            view.Controller = controller;
            _activeView = view;
            _activeController = controller;
            _showingSelector = true;
        }
        catch (Exception exception)
        {
            _showingSelector = false;
            _log.LogError($"Existing-person selector could not open: {exception.Message}");
            ShowStatus("Existing-person selector failed: " + exception.Message);
        }
    }

    private void OnSelectorClosed(ExistingPersonSelectionResult result)
    {
        _showingSelector = false;
        _activeView = null;
        _activeController = null;
        _coordinator.ResetCommitObservation();
        if (!result.Confirmed)
        {
            ShowStatus("Existing-person selection was cancelled.");
            return;
        }

        try
        {
            var outcome = _coordinator.Apply(result);
            ShowStatus(_coordinator.LastStatus);
            if (outcome.Status != SelectionApplyStatus.Applied)
            {
                _log.LogWarning(outcome.Error ?? "Selection apply failed.");
            }
        }
        catch (Exception exception)
        {
            _log.LogError($"Existing-person selection could not be applied: {exception.Message}");
            ShowStatus("Selection failed: " + exception.Message);
        }
    }

    internal void OnProcessReplies(object subsystem)
    {
        if (_disposed || _ticking)
        {
            return;
        }

        _ticking = true;
        try
        {
            if (_dispatcher is MainThreadDispatcher concrete)
            {
                concrete.Pump();
            }

            if (!_startupResumeDone)
            {
                if (_startupResumeAttempts == 0)
                {
                    _coordinator.BeginManagerCreationLifecycle();
                }

                var startup = _coordinator.Resume();
                _startupResumeAttempts++;
                if (startup.Status != IdentityCreationStatus.Failed || _startupResumeAttempts >= 5)
                {
                    _startupResumeDone = true;
                }

                if (startup.Status != IdentityCreationStatus.None)
                {
                    ShowStatus(_coordinator.LastStatus);
                }
            }

            if (!_coordinator.HasPendingIdentity)
            {
                _coordinator.ResetCommitObservation();
                return;
            }

            if (_coordinator.HasObservedCommit())
            {
                _coordinator.Complete();
                ShowStatus(_coordinator.LastStatus);
            }
        }
        catch (Exception exception)
        {
            _log.LogWarning($"Existing-person lifecycle tick failed: {exception.Message}");
        }
        finally
        {
            _ticking = false;
        }
    }

    internal void OnSendEvent(object[] args)
    {
        if (_disposed || args is null || args.Length == 0 || args[0] is null)
        {
            return;
        }

        uint eventId;
        try
        {
            eventId = Convert.ToUInt32(args[0], CultureInfo.InvariantCulture);
        }
        catch (Exception)
        {
            return;
        }

        switch (eventId)
        {
            case 8: // EventFmxLoadGame
            case 10: // EventFmxLoadedSaveGame
            case 13: // EventFmxContinueGame
                _coordinator.BeginManagerCreationLifecycle();
                var resumed = _coordinator.Resume();
                if (resumed.Status != IdentityCreationStatus.None)
                {
                    ShowStatus(_coordinator.LastStatus);
                }

                break;
            case 67: // EventFmxAbortAddManager
                var cancelled = _coordinator.Cancel();
                ShowStatus(_coordinator.LastStatus);
                break;
            default:
                break;
        }
    }

    internal void OnManagerCreationOpened(object module)
    {
        if (_disposed)
        {
            return;
        }

        _coordinator.BeginManagerCreationLifecycle();
        _module = module;
        _root = _ui.FindRootVisualElement() ?? _root;
        if (_root is not null)
        {
            _ui.Add(_root, _actionOverlay);
            _log.LogInfo($"Use Existing Person action attached to {_root.GetType().Name}.");
        }
        else
        {
            _log.LogWarning("Manager creation opened but no UI Toolkit root visual element was found.");
        }
    }

    internal void OnManagerCreationClosed(object module)
    {
        if (_disposed)
        {
            return;
        }

        _coordinator.ResetCommitObservation();
        if (_activeController is { IsClosed: false } controller)
        {
            try
            {
                controller.Execute(SelectorCommand.Cancel);
            }
            catch (Exception)
            {
                // The selector is closing anyway.
            }
        }

        _module = null;
        try
        {
            if (_root is not null)
            {
                _ui.Remove(_actionOverlay);
            }
        }
        catch (Exception)
        {
            // Best effort cleanup.
        }

        if (_coordinator.HasPendingIdentity)
        {
            _coordinator.Cancel();
            ShowStatus(_coordinator.LastStatus);
        }
    }

    private static class Hooks
    {
        private static void OnProcessReplies(object __instance)
        {
            VolatileRead()?.OnProcessReplies(__instance);
        }

        private static void OnSendEvent(object[] __args)
        {
            VolatileRead()?.OnSendEvent(__args);
        }

        private static void OnManagerCreationOpened(object __instance)
        {
            VolatileRead()?.OnManagerCreationOpened(__instance);
        }

        private static void OnManagerCreationClosed(object __instance)
        {
            VolatileRead()?.OnManagerCreationClosed(__instance);
        }

        private static ManagerCreationUiHost? VolatileRead() => System.Threading.Volatile.Read(ref s_active);
    }
}
