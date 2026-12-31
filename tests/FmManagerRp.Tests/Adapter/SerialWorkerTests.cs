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
    public void Dispose_ReturnsWhileWorkIsStillRunning()
    {
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var finished = false;
        var worker = new SerialWorker("test");
        worker.Run(() =>
        {
            started.Set();
            release.Wait(TimeSpan.FromSeconds(30));
            finished = true;
        });
        Assert.True(started.Wait(TimeSpan.FromSeconds(10)));

        // The running work stands for a read that waits for a game tick the caller is holding up.
        worker.Dispose();

        Assert.False(finished);
        release.Set();
    }

    [Fact]
    public void Dispose_DropsWorkThatHasNotStarted_AndWorkAskedForLater()
    {
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var ran = 0;
        Thread? thread = null;
        var worker = new SerialWorker("test");
        worker.Run(() =>
        {
            thread = Thread.CurrentThread;
            started.Set();
            release.Wait(TimeSpan.FromSeconds(30));
        });
        worker.Run(() => Interlocked.Increment(ref ran));
        Assert.True(started.Wait(TimeSpan.FromSeconds(10)));

        worker.Dispose();
        worker.Run(() => Interlocked.Increment(ref ran));
        release.Set();

        Assert.True(thread!.Join(TimeSpan.FromSeconds(10)));
        Assert.Equal(0, ran);
    }

    [Fact]
    public void WorkThatIsStillRunningWhenTheWorkerIsDisposed_CanAskForMore_AndNothingBreaks()
    {
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var failures = new List<Exception>();
        var ran = 0;
        Thread? thread = null;
        SerialWorker? worker = null;
        worker = new SerialWorker("test", failures.Add);
        worker.Run(() =>
        {
            thread = Thread.CurrentThread;
            started.Set();
            release.Wait(TimeSpan.FromSeconds(30));

            // The queue is closed by now; asking for more must neither run nor throw.
            worker.Run(() => Interlocked.Increment(ref ran));
        });
        Assert.True(started.Wait(TimeSpan.FromSeconds(10)));

        worker.Dispose();
        worker.Dispose();
        release.Set();

        Assert.True(thread!.Join(TimeSpan.FromSeconds(10)));
        Assert.Empty(failures);
        Assert.Equal(0, ran);
        worker.Run(() => Interlocked.Increment(ref ran));
        Assert.Equal(0, ran);
    }
}
