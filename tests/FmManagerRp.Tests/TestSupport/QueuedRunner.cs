using System;
using System.Collections.Generic;
using FmManagerRp.Adapter.Threading;

namespace FmManagerRp.Tests.TestSupport;

/// <summary>Holds background work until the test runs it, as a worker that is still busy does.</summary>
internal sealed class QueuedRunner : IBackgroundRunner
{
    private readonly Queue<Action> _queue = new();

    public int Pending => _queue.Count;

    public void Run(Action work) => _queue.Enqueue(work);

    public void RunNext() => _queue.Dequeue()();

    public void RunAll()
    {
        while (_queue.Count > 0)
        {
            RunNext();
        }
    }
}
