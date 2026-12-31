using System;
using System.IO;
using System.Linq;
using System.Reflection;
using FmManagerRp.Adapter.Fm;
using Xunit;

namespace FmManagerRp.Tests.TestSupport;

/// <summary>
/// Finds an installed FM27 with BepInEx's generated interop assemblies, so tests can check the
/// adapter's run-time lookups against the real game without starting it. CI has no game; there
/// the tests that need one are skipped.
/// </summary>
internal static class GameInstall
{
    private const string EnvironmentVariable = "FM27_GAME_DIR";

    private static readonly string[] DefaultLocations =
    {
        @"C:\Program Files (x86)\Steam\steamapps\common\Football Manager 27",
        "/mnt/c/Program Files (x86)/Steam/steamapps/common/Football Manager 27",
    };

    private static readonly object Gate = new();
    private static bool s_resolving;

    public static string? InteropDirectory { get; } = FindInteropDirectory();

    /// <summary>Points the adapter's type lookups at the installed game's interop assemblies.</summary>
    public static void UseInteropAssemblies()
    {
        var interop = InteropDirectory
            ?? throw new InvalidOperationException("No FM27 installation with BepInEx interop assemblies was found.");
        lock (Gate)
        {
            FmAssemblies.InteropDirectoryOverride = interop;
            if (s_resolving)
            {
                return;
            }

            // The interop assemblies depend on each other and on BepInEx's core assemblies.
            var directories = new[] { interop, Path.Combine(Path.GetDirectoryName(interop)!, "core") };
            AppDomain.CurrentDomain.AssemblyResolve += (_, request) =>
            {
                var file = new AssemblyName(request.Name).Name + ".dll";
                var path = directories.Select(directory => Path.Combine(directory, file)).FirstOrDefault(File.Exists);
                return path is null ? null : Assembly.LoadFrom(path);
            };
            s_resolving = true;
        }
    }

    private static string? FindInteropDirectory()
    {
        var configured = Environment.GetEnvironmentVariable(EnvironmentVariable);
        var candidates = string.IsNullOrWhiteSpace(configured)
            ? DefaultLocations
            : new[] { configured };
        return candidates
            .Select(game => Path.Combine(game, "BepInEx", "interop"))
            .FirstOrDefault(interop => File.Exists(Path.Combine(interop, "FM.UI.dll")));
    }
}

/// <summary>A test that needs the installed game's interop assemblies; skipped where there are none.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class GameInteropFactAttribute : FactAttribute
{
    public GameInteropFactAttribute()
    {
        if (GameInstall.InteropDirectory is null)
        {
            Skip = "FM27 with BepInEx interop assemblies is not installed (set FM27_GAME_DIR to check against a game).";
        }
    }
}
