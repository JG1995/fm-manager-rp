using FmManagerRp.Core.Creation;

namespace FmManagerRp.Tests.TestSupport;

/// <summary>A compatibility guard a test switches between a supported and an unsupported game.</summary>
internal sealed class FakeCompatibilityGuard : ICompatibilityGuard
{
    public string GameBuild { get; set; } = "27.2.1+2536568";

    /// <summary>Why the running game is unsupported; null while it is supported.</summary>
    public string? Error { get; set; }

    public string? Check() => Error;
}
