using System;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;

namespace FmManagerRp.Adapter.Fm;

/// <summary>
/// Finds FM27's generated interop types at run time, so the adapter builds without the game's
/// proprietary assemblies and fails closed when a type is missing.
/// </summary>
internal static class FmAssemblies
{
    // Where the types the adapter names live. A type is looked for in its own assembly first.
    private static readonly string[] KnownAssemblies =
    {
        "FM.UI",
        "FM.GamePlugin",
        "SI.Bindable",
        "SI.Bindable.Reference.Core",
        "SI.Interop",
        "SI.Core",
        "Il2Cppmscorlib",
    };

    /// <summary>
    /// The folder holding the interop assemblies. BepInEx's own folder in the game; a test names
    /// the installed game's folder to check every lookup without starting the game.
    /// </summary>
    public static string? InteropDirectoryOverride { get; set; }

    public static Type Find(string assemblyName, string typeName) =>
        TryFind(assemblyName, typeName)
        ?? throw new InvalidOperationException($"FM interop type '{typeName}' was not found in {assemblyName}.");

    public static Type? TryFind(string assemblyName, string typeName)
    {
        try
        {
            return LoadedOrInterop(assemblyName)?.GetType(typeName, throwOnError: false);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Finds a type by its full name alone, as the game reports the class of an object.</summary>
    public static Type? TryFindByName(string typeName)
    {
        foreach (var assemblyName in KnownAssemblies)
        {
            if (TryFind(assemblyName, typeName) is { } type)
            {
                return type;
            }
        }

        return null;
    }

    private static Assembly? LoadedOrInterop(string assemblyName)
    {
        var loaded = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(candidate => candidate.GetName().Name == assemblyName);
        if (loaded is not null)
        {
            return loaded;
        }

        var directory = InteropDirectoryOverride;
        if (directory is null)
        {
            try
            {
                return Assembly.Load(assemblyName);
            }
            catch (Exception)
            {
                directory = Path.Combine(Paths.BepInExRootPath, "interop");
            }
        }

        var path = Path.Combine(directory, assemblyName + ".dll");
        return File.Exists(path) ? Assembly.LoadFrom(path) : null;
    }
}
