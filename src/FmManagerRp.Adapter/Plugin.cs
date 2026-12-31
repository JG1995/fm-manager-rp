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

    public override void Load()
    {
        Log.LogInfo($"{PluginName} {PluginVersion} loaded.");
    }

    public override bool Unload()
    {
        Dispose();
        return true;
    }

    public void Dispose()
    {
    }
}
