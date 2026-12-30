using System;
using System.Collections.Generic;
using System.Linq;

namespace FmManagerRp.Core.Compatibility;

public sealed record CompatibilityProfile(
    IReadOnlyCollection<string> SupportedGameBuilds,
    IReadOnlyCollection<string> RequiredInteropMembers);

public sealed record CompatibilityResult(bool IsSupported, IReadOnlyList<string> Reasons)
{
    public static CompatibilityResult Supported() => new(true, Array.Empty<string>());

    public static CompatibilityResult Unsupported(IReadOnlyList<string> reasons) => new(false, reasons);
}

public sealed class CompatibilityGate
{
    private readonly CompatibilityProfile _profile;

    public CompatibilityGate(CompatibilityProfile profile)
    {
        _profile = profile ?? throw new ArgumentNullException(nameof(profile));
    }

    public CompatibilityResult Evaluate(string? gameBuild, IReadOnlyCollection<string>? resolvedMembers)
    {
        var reasons = new List<string>();

        if (_profile.SupportedGameBuilds.Count == 0)
        {
            reasons.Add("No supported game builds are configured.");
        }
        else if (string.IsNullOrWhiteSpace(gameBuild) || !_profile.SupportedGameBuilds.Contains(gameBuild, StringComparer.Ordinal))
        {
            reasons.Add($"Unsupported game build '{gameBuild ?? "<unknown>"}'.");
        }

        if (_profile.RequiredInteropMembers.Count == 0)
        {
            reasons.Add("No required interop members are configured.");
        }
        else
        {
            var resolved = resolvedMembers ?? Array.Empty<string>();
            foreach (var missing in _profile.RequiredInteropMembers.Where(member => !resolved.Contains(member, StringComparer.Ordinal)))
            {
                reasons.Add($"Missing required interop member '{missing}'.");
            }
        }

        return reasons.Count == 0 ? CompatibilityResult.Supported() : CompatibilityResult.Unsupported(reasons);
    }
}
