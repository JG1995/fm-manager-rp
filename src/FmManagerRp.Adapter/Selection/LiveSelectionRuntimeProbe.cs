using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using FmManagerRp.Adapter.Fm;

namespace FmManagerRp.Adapter.Selection;

/// <summary>
/// Resolves the running game's build and the required FM27 interop members at run time. Unknown
/// builds, unloaded interop assemblies, and missing members fail closed; a supported contract is
/// cached, while an unavailable result is re-probed so a late game-screen load can still succeed.
/// </summary>
public sealed class LiveSelectionRuntimeProbe : ISelectionRuntimeProbe
{
    public static LiveSelectionRuntimeProbe Instance { get; } = new();

    private readonly Func<string?> _buildProvider;
    private readonly Func<SelectionContract, IReadOnlyCollection<string>?> _membersProvider;
    private readonly Func<string, string, Type?> _typeFinder;
    private readonly object _gate = new();
    private SelectionContractResolution? _supported;

    public LiveSelectionRuntimeProbe()
        : this(ReadRunningGameBuild, null)
    {
    }

    internal LiveSelectionRuntimeProbe(
        Func<string?>? buildProvider,
        Func<SelectionContract, IReadOnlyCollection<string>?>? membersProvider,
        Func<string, string, Type?>? typeFinder = null)
    {
        _buildProvider = buildProvider ?? ReadRunningGameBuild;
        _typeFinder = typeFinder ?? FmReflection.TryFind;
        _membersProvider = membersProvider ?? ResolveLiveMembers;
    }

    public SelectionContractResolution Resolve()
    {
        lock (_gate)
        {
            if (_supported is not null)
            {
                return _supported;
            }
        }

        var contract = SelectionContractCatalog.Current;
        string? build;
        try
        {
            build = _buildProvider();
        }
        catch (Exception)
        {
            build = null;
        }

        IReadOnlyCollection<string>? resolved;
        try
        {
            resolved = _membersProvider(contract);
        }
        catch (Exception)
        {
            resolved = Array.Empty<string>();
        }

        var resolution = SelectionContractCatalog.Resolve(build, resolved);
        if (resolution.IsSupported)
        {
            lock (_gate)
            {
                _supported = resolution;
            }

            return resolution;
        }

        var reasons = resolution.Reasons.Count > 0
            ? resolution.Reasons
            : new[] { "The running game build does not match the captured selection contract." };
        return SelectionContractResolution.Unsupported(new[]
        {
            "The existing-person operation is not supported: " + string.Join(" ", reasons),
        });
    }

    private static string? ReadRunningGameBuild()
    {
        var path = FindGamePluginPath();
        if (path is null)
        {
            return null;
        }

        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            if (!string.IsNullOrWhiteSpace(info.ProductVersion))
            {
                return info.ProductVersion.Trim();
            }

            if (!string.IsNullOrWhiteSpace(info.FileVersion))
            {
                return info.FileVersion.Trim();
            }
        }
        catch (Exception)
        {
            // Fall through to no build, which fails closed.
        }

        return null;
    }

    private static string? FindGamePluginPath()
    {
        try
        {
            foreach (ProcessModule module in Process.GetCurrentProcess().Modules)
            {
                if (string.Equals(module.ModuleName, "game_plugin.dll", StringComparison.OrdinalIgnoreCase)
                    && File.Exists(module.FileName))
                {
                    return module.FileName;
                }
            }
        }
        catch (Exception)
        {
            // Module enumeration is unavailable on non-Windows hosts; check the game folder layout.
        }

        try
        {
            var root = Paths.GameRootPath;
            if (!string.IsNullOrEmpty(root))
            {
                var candidates = new[]
                {
                    Path.Combine(root, "fm_Data", "Plugins", "x86_64", "game_plugin.dll"),
                    Path.Combine(root, "..", "fm_Data", "Plugins", "x86_64", "game_plugin.dll"),
                };
                foreach (var candidate in candidates)
                {
                    if (File.Exists(candidate))
                    {
                        return Path.GetFullPath(candidate);
                    }
                }
            }
        }
        catch (Exception)
        {
            // The path lookup is best effort.
        }

        return null;
    }

    private IReadOnlyCollection<string> ResolveLiveMembers(SelectionContract contract)
    {
        var resolved = new HashSet<string>(StringComparer.Ordinal);
        var catalogs = new Dictionary<Type, FmPropertyCatalog>();
        foreach (var required in contract.Compatibility.RequiredInteropMembers)
        {
            if (TryResolveMember(required, catalogs))
            {
                resolved.Add(required);
            }
        }

        return resolved;
    }

    private bool TryResolveMember(string required, Dictionary<Type, FmPropertyCatalog> catalogs)
    {
        // A required type is resolved on its own; only a dotted member is split into type and member.
        var wholeType = FindInteropType(required);
        if (wholeType is not null)
        {
            return true;
        }

        var separator = required.LastIndexOf('.');
        if (separator <= 0 || separator >= required.Length - 1)
        {
            return false;
        }

        var typeName = required.Substring(0, separator);
        var memberName = required.Substring(separator + 1);
        var type = FindInteropType(typeName);
        if (type is null)
        {
            return false;
        }

        try
        {
            if (type.GetMember(memberName, BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance).Length > 0)
            {
                return true;
            }

            if (!catalogs.TryGetValue(type, out var catalog))
            {
                catalog = FmPropertyCatalog.ForDescriptor(type);
                catalogs[type] = catalog;
            }

            return catalog.TryGetId(memberName, out _);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private Type? FindInteropType(string typeName)
    {
        var assemblyName = typeName.StartsWith("FM.UI.", StringComparison.Ordinal)
            ? "FM.UI"
            : typeName.StartsWith("FM.GamePlugin.", StringComparison.Ordinal)
                ? "FM.GamePlugin"
                : typeName.StartsWith("SI.", StringComparison.Ordinal)
                    ? typeName.Split('.')[0] + "." + typeName.Split('.')[1]
                    : null;
        return assemblyName is null ? null : _typeFinder(assemblyName, typeName);
    }
}
