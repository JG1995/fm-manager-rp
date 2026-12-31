using System;
using FmManagerRp.Adapter.Threading;

namespace FmManagerRp.Tests.TestSupport;

/// <summary>Runs background work at once on the calling thread, so a test sees its effect without waiting.</summary>
internal sealed class InlineRunner : IBackgroundRunner
{
    public int Runs { get; private set; }

    public void Run(Action work)
    {
        Runs++;
        work();
    }
}
