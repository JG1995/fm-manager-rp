using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using FmManagerRp.Core.Creation;

namespace FmManagerRp.Adapter.Selection;

/// <summary>What the compatibility guard asks of the running game.</summary>
internal interface ISelectionRuntimeProbe
{
    /// <summary>The game's build string, or null when it cannot be told.</summary>
    string? GameBuild();

    bool HasType(string typeName);

    bool HasMember(string typeName, string member);
}

/// <summary>
/// Decides whether the running game is one the selection contract was established on: a supported
/// build that has every reference class and property the reads use. Anything unknown or missing
/// fails closed, before FM is read or written.
/// </summary>
internal sealed class SelectionCompatibility : ICompatibilityGuard
{
    private readonly ISelectionRuntimeProbe _probe;
    private readonly CompatibilityGate _gate;
    private bool _supported;

    public SelectionCompatibility(ISelectionRuntimeProbe probe)
    {
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        _gate = new CompatibilityGate(new CompatibilityProfile(
            SelectionContract.SupportedGameBuilds,
            SelectionContract.RequiredTypes
                .Concat(SelectionContract.RequiredMembers.Select(member => member.ToString()))
                .ToArray()));
    }

    public string GameBuild => SelectionContract.SupportedGameBuild;

    public string? Check()
    {
        // A game cannot lose a class while it runs, so a supported answer stands. An unsupported
        // one is asked again: FM's interop assemblies may load after the plugin does.
        if (Volatile.Read(ref _supported))
        {
            return null;
        }

        // No lock is held while the probe is asked: it may wait for the game's main thread, and
        // that thread may be the other caller.
        var result = _gate.Evaluate(_probe.GameBuild(), Resolved());
        if (result.IsSupported)
        {
            Volatile.Write(ref _supported, true);
            return null;
        }

        return "Selecting an existing person is unavailable in this game: " + string.Join(" ", result.Reasons);
    }

    private IReadOnlyCollection<string> Resolved()
    {
        var resolved = new List<string>();
        foreach (var typeName in SelectionContract.RequiredTypes)
        {
            var hasType = _probe.HasType(typeName);
            if (hasType)
            {
                resolved.Add(typeName);
            }

            foreach (var member in SelectionContract.RequiredMembers.Where(member => member.TypeName == typeName))
            {
                // A class that is missing is reported once, not again for each of its properties.
                if (!hasType || _probe.HasMember(member.TypeName, member.Member))
                {
                    resolved.Add(member.ToString());
                }
            }
        }

        return resolved;
    }
}
