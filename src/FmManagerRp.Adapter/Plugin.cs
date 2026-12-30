using System;
using System.IO;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using FmManagerRp.Adapter.Creation;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Adapter.UI;
using FmManagerRp.Core.Journal;
using HarmonyLib;

namespace FmManagerRp.Adapter;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BasePlugin, IDisposable
{
    public const string PluginGuid = "com.jg1995.fm-manager-rp";
    public const string PluginName = "FM Manager RP";
    public const string PluginVersion = "0.1.0";

    private Harmony? _harmony;
    private ManagerCreationUiHost? _uiHost;

    public override void Load()
    {
        Log.LogInfo($"{PluginName} {PluginVersion} loaded.");

        var contract = SelectionContractCatalog.Current;
        var dispatcher = new MainThreadDispatcher();
        var compatibility = SelectionCompatibility.CurrentRuntime;
        var interop = new LiveSelectionInterop(contract, dispatcher, Log);
        var journalPath = Path.Combine(Paths.ConfigPath, "FmManagerRp", "identity-operation.json");
        var journal = new OperationJournal(journalPath);
        var selector = new ExistingPersonSelector(interop, contract, dispatcher, compatibility);
        var creation = IdentityCreationComposition.Create(
            interop,
            contract,
            journal,
            dispatcher,
            compatibility: compatibility);

        _harmony = new Harmony(PluginGuid);
        _uiHost = ManagerCreationUiHost.TryCreate(
            _harmony,
            selector,
            creation,
            journal,
            interop,
            dispatcher,
            Log);
        if (_uiHost is null)
        {
            Log.LogWarning(
                "Existing-person selection is unavailable because the manager-creation UI could not be bound.");
        }
        else
        {
            Log.LogInfo($"Existing-person selection wired with journal {journalPath}.");
        }
    }

    public override bool Unload()
    {
        Dispose();
        return true;
    }

    public void Dispose()
    {
        _harmony?.UnpatchSelf();
        _uiHost?.Dispose();
        _uiHost = null;
        _harmony = null;
    }
}
