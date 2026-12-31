using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using BepInEx;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;

namespace FmManagerRp.Adapter.Fm;

/// <summary>
/// Answers the compatibility guard from the running game: the build of its simulation core, the
/// interop classes BepInEx generated for it, and the properties each reference class declares.
/// A question that cannot be answered counts as "no", so the guard fails closed.
/// </summary>
internal sealed class LiveSelectionRuntimeProbe : ISelectionRuntimeProbe
{
    private const string SimulationCore = "game_plugin.dll";
    private const int AskAgainAfterMilliseconds = 2000;

    private readonly FmGateway _gateway;
    private readonly IMainThreadDispatcher _dispatcher;
    private readonly object _gate = new();
    private readonly Dictionary<string, IReadOnlyCollection<string>> _declaredByType = new(StringComparer.Ordinal);
    private string? _build;
    private long _askAgainAt;

    public LiveSelectionRuntimeProbe(FmGateway gateway, IMainThreadDispatcher dispatcher)
    {
        _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    public string? GameBuild()
    {
        lock (_gate)
        {
            return _build ??= ReadBuild();
        }
    }

    public bool HasType(string typeName) => FmAssemblies.TryFindByName(typeName) is not null;

    public bool HasMember(string typeName, string member)
    {
        IReadOnlyCollection<string>? declared;
        lock (_gate)
        {
            _declaredByType.TryGetValue(typeName, out declared);
        }

        if (declared is null)
        {
            // Asked outside the lock: the answer waits for the game's thread, which may itself be
            // waiting to ask.
            declared = ListDeclared(typeName);

            // A class that lists nothing was probably asked too early; the next check asks again.
            if (declared.Count > 0)
            {
                lock (_gate)
                {
                    _declaredByType[typeName] = declared;
                }
            }
        }

        return declared.Contains(member);
    }

    private IReadOnlyCollection<string> ListDeclared(string typeName)
    {
        if (Environment.TickCount64 < Interlocked.Read(ref _askAgainAt))
        {
            return Array.Empty<string>();
        }

        try
        {
            // The class fills in its table by running game code, which belongs on the game's thread.
            return _dispatcher.Invoke(() => _gateway.ListDeclaredProperties(typeName));
        }
        catch (TimeoutException)
        {
            // The game's thread is not ticking: it is loading, or has not started. Every other
            // class of this check would wait out the same timeout, so none is asked for a moment.
            Interlocked.Exchange(ref _askAgainAt, Environment.TickCount64 + AskAgainAfterMilliseconds);
            return Array.Empty<string>();
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }

    private static string? ReadBuild()
    {
        try
        {
            var path = LoadedCorePath() ?? InstalledCorePath();
            var version = path is null ? null : FileVersionInfo.GetVersionInfo(path).ProductVersion?.Trim();
            return string.IsNullOrEmpty(version) ? null : version;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // The module FM actually loaded is the truth; the file on disk can already be a newer build.
    private static string? LoadedCorePath()
    {
        using var process = Process.GetCurrentProcess();
        foreach (ProcessModule module in process.Modules)
        {
            if (string.Equals(module.ModuleName, SimulationCore, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrEmpty(module.FileName))
            {
                return module.FileName;
            }
        }

        return null;
    }

    private static string? InstalledCorePath()
    {
        var path = Path.Combine(Paths.GameRootPath, "fm_Data", "Plugins", "x86_64", SimulationCore);
        return File.Exists(path) ? path : null;
    }
}
