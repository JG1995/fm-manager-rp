using System;
using BepInEx;
using BepInEx.Unity.IL2CPP;

namespace FmManagerRp.Adapter;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BasePlugin, IDisposable
{
    public const string PluginGuid = "com.jg1995.fm-manager-rp";
    public const string PluginName = "FM Manager RP";
    public const string PluginVersion = "0.1.0";

    private PluginRuntime? _runtime;

    internal PluginRuntime? Runtime
    {
        get => _runtime;
        set => _runtime = value;
    }

    public override void Load()
    {
        Log.LogInfo($"{PluginName} {PluginVersion} loaded.");

        var runtime = PluginRuntime.Create(Paths.ConfigPath, Log);
        _runtime = runtime;
        if (runtime.UiHost is null)
        {
            Log.LogWarning(
                "Existing-person selection is unavailable because the manager-creation UI could not be bound.");
        }
        else
        {
            Log.LogInfo($"Existing-person selection wired with journal {runtime.JournalPath}.");
        }
    }

    public override bool Unload()
    {
        Dispose();
        return true;
    }

    public void Dispose() => DisposeRuntime(ref _runtime);

    internal static void DisposeRuntime(ref PluginRuntime? runtime)
    {
        runtime?.Dispose();
        runtime = null;
    }
}
