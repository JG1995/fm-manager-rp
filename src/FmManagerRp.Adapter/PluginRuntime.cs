using System;
using System.IO;
using BepInEx.Logging;
using FmManagerRp.Adapter.Creation;
using FmManagerRp.Adapter.Lifecycle;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Adapter.UI;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.Journal;
using HarmonyLib;

namespace FmManagerRp.Adapter;

/// <summary>
/// The plugin's composed object graph. It owns the live interop bridge, the harmony instance, and
/// the manager-creation UI host so unloading releases every hook and static bridge reference.
/// </summary>
internal sealed class PluginRuntime : IDisposable
{
    private bool _disposed;

    internal PluginRuntime(
        SelectionContract contract,
        MainThreadDispatcher dispatcher,
        SelectionCompatibility compatibility,
        LiveSelectionInterop interop,
        string journalPath,
        OperationJournal journal,
        ExistingPersonSelector selector,
        ExistingPersonIdentityCreation creation,
        Harmony harmony,
        ManagerCreationUiHost? uiHost)
    {
        Contract = contract;
        Dispatcher = dispatcher;
        Compatibility = compatibility;
        Interop = interop;
        JournalPath = journalPath;
        Journal = journal;
        Selector = selector;
        Creation = creation;
        Harmony = harmony;
        UiHost = uiHost;
    }

    public SelectionContract Contract { get; }

    public MainThreadDispatcher Dispatcher { get; }

    public SelectionCompatibility Compatibility { get; }

    public LiveSelectionInterop Interop { get; }

    public string JournalPath { get; }

    public OperationJournal Journal { get; }

    public ExistingPersonSelector Selector { get; }

    public ExistingPersonIdentityCreation Creation { get; }

    public Harmony Harmony { get; }

    public ManagerCreationUiHost? UiHost { get; }

    public bool Disposed => _disposed;

    public static PluginRuntime Create(string configPath, ManualLogSource log) =>
        Create(configPath, log, null, null, true);

    internal static PluginRuntime Create(
        string configPath,
        ManualLogSource log,
        Func<SelectionContract, IMainThreadDispatcher, ManualLogSource, LiveSelectionInterop>? interopFactory,
        Func<IFmUi?>? uiFactory,
        bool installHooks)
    {
        var contract = SelectionContractCatalog.Current;
        var dispatcher = new MainThreadDispatcher();
        var compatibility = SelectionCompatibility.CurrentRuntime;
        var interop = interopFactory is null
            ? new LiveSelectionInterop(contract, dispatcher, log)
            : interopFactory(contract, dispatcher, log);
        interop.Initialize();
        var journalPath = Path.Combine(configPath, "FmManagerRp", "identity-operation.json");
        var journal = new OperationJournal(journalPath);
        var selector = new ExistingPersonSelector(interop, contract, dispatcher, compatibility);
        var creation = IdentityCreationComposition.Create(
            interop,
            contract,
            journal,
            dispatcher,
            compatibility: compatibility);
        var harmony = new Harmony(Plugin.PluginGuid);
        var uiHost = ManagerCreationUiHost.TryCreate(
            harmony,
            selector,
            creation,
            journal,
            interop,
            dispatcher,
            log,
            uiFactory,
            installHooks);
        return new PluginRuntime(
            contract,
            dispatcher,
            compatibility,
            interop,
            journalPath,
            journal,
            selector,
            creation,
            harmony,
            uiHost);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UiHost?.Dispose();
        Interop.Dispose();
        Harmony.UnpatchSelf();
    }
}
