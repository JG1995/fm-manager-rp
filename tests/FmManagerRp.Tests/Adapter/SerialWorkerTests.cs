using System;
using System.Collections.Generic;
using System.Threading;
using FmManagerRp.Adapter.Threading;
using Xunit;

namespace FmManagerRp.Tests.Adapter;

public sealed class SerialWorkerTests
{
    [Fact]
    public void Run_ExecutesWorkInOrder_AwayFromTheCallingThread()
    {
        var order = new List<int>();
        var workerThread = -1;
        using var done = new ManualResetEventSlim();
        using var worker = new SerialWorker("test");

        worker.Run(() => order.Add(1));
        worker.Run(() => order.Add(2));
        worker.Run(() =>
        {
            workerThread = Environment.CurrentManagedThreadId;
            order.Add(3);
            done.Set();
        });

        Assert.True(done.Wait(TimeSpan.FromSeconds(10)));
        Assert.Equal(new[] { 1, 2, 3 }, order);
        Assert.NotEqual(Environment.CurrentManagedThreadId, workerThread);
    }

    [Fact]
    public void FailedWork_IsReported_AndLaterWorkStillRuns()
    {
        Exception? reported = null;
        using var done = new ManualResetEventSlim();
        using var worker = new SerialWorker("test", exception => reported = exception);

        worker.Run(() => throw new InvalidOperationException("boom"));
        worker.Run(done.Set);

        Assert.True(done.Wait(TimeSpan.FromSeconds(10)));
        Assert.IsType<InvalidOperationException>(reported);
    }

    [Fact]
    public void Dispose_FinishesQueuedWork_AndDropsWorkAskedForLater()
    {
        var ran = 0;
        var worker = new SerialWorker("test");
        worker.Run(() =>
        {
            Thread.Sleep(50);
            Interlocked.Increment(ref ran);
        });
        worker.Run(() => Interlocked.Increment(ref ran));

        worker.Dispose();
        worker.Run(() => Interlocked.Increment(ref ran));

        Assert.Equal(2, ran);
    }
}
