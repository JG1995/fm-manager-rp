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

    public override void Load()
    {
        Log.LogInfo($"{PluginName} {PluginVersion} loaded.");
        var traceInterop = Config.Bind(
            "Diagnostics",
            "TraceInterop",
            false,
            "Record what the plugin asks FM and what FM answers in BepInEx/" + PluginRuntime.TraceFileName
            + ". Local only; values are shortened. Leave off unless you are checking the plugin against a game build.");
        _runtime = PluginRuntime.TryCreate(
            new PluginSettings(Paths.ConfigPath, Paths.BepInExRootPath, traceInterop.Value),
            Log);
        if (_runtime is null)
        {
            Log.LogWarning("Existing-person selection is unavailable in this game build.");
            return;
        }

        Log.LogInfo(
            $"Existing-person selection is ready; the operation journal is {_runtime.JournalPath}"
            + (_runtime.IsTracing ? "; the interop trace is on." : "."));
    }

    public override bool Unload()
    {
        Dispose();
        return true;
    }

    public void Dispose()
    {
        _runtime?.Dispose();
        _runtime = null;
    }
}
