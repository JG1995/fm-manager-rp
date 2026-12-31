using System;
using System.Collections.Generic;
using System.Threading;
using FmManagerRp.Adapter.Threading;
using Xunit;

namespace FmManagerRp.Tests.Adapter;

public sealed class MainThreadDispatcherTests
{
    [Fact]
    public void Post_FromWorker_ExecutesOnlyWhenPumpedOnMainThread()
    {
        var dispatcher = new MainThreadDispatcher();
        var mainThreadId = Environment.CurrentManagedThreadId;
        var executedOn = -1;
        var executed = 0;

        var worker = new Thread(() =>
        {
            dispatcher.Post(() =>
            {
                executedOn = Environment.CurrentManagedThreadId;
                executed++;
            });
        });
        worker.Start();
        worker.Join();

        Assert.Equal(0, executed);
        Assert.True(dispatcher.IsMainThread);
        Assert.Equal(1, dispatcher.Pump());
        Assert.Equal(1, executed);
        Assert.Equal(mainThreadId, executedOn);
    }

    [Fact]
    public void BindToCurrentThread_MakesTheTickingThreadTheMainThread()
    {
        var dispatcher = new MainThreadDispatcher();
        var pumped = 0;
        var boundThreadIsMain = false;
        dispatcher.Post(() => pumped++);

        var ticking = new Thread(() =>
        {
            dispatcher.BindToCurrentThread();
            boundThreadIsMain = dispatcher.IsMainThread;
            dispatcher.Pump();
        });
        ticking.Start();
        ticking.Join();

        Assert.True(boundThreadIsMain);
        Assert.Equal(1, pumped);
        Assert.False(dispatcher.IsMainThread);
    }

    [Fact]
    public void Post_PreservesFifoOrder()
    {
        var dispatcher = new MainThreadDispatcher();
        var order = new List<int>();
        dispatcher.Post(() => order.Add(1));
        dispatcher.Post(() => order.Add(2));
        dispatcher.Post(() => order.Add(3));

        dispatcher.Pump();

        Assert.Equal(new[] { 1, 2, 3 }, order);
    }

    [Fact]
    public void Pump_FromWorkerThread_Throws()
    {
        var dispatcher = new MainThreadDispatcher();
        Exception? error = null;
        var worker = new Thread(() =>
        {
            try
            {
                dispatcher.Pump();
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        worker.Start();
        worker.Join();

        Assert.IsType<InvalidOperationException>(error);
        Assert.True(dispatcher.IsMainThread);
    }

    [Fact]
    public void Invoke_FromWorker_MarshalsToMainThreadAndReturnsResult()
    {
        var dispatcher = new MainThreadDispatcher();
        var mainThreadId = Environment.CurrentManagedThreadId;
        var callbackThreadId = -1;
        var result = 0;
        Exception? error = null;

        var worker = new Thread(() =>
        {
            try
            {
                result = dispatcher.Invoke(() =>
                {
                    callbackThreadId = Environment.CurrentManagedThreadId;
                    return 42;
                });
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        worker.Start();
        var pumpUntil = DateTime.UtcNow.AddSeconds(5);
        while (worker.IsAlive && DateTime.UtcNow < pumpUntil)
        {
            dispatcher.Pump();
            Thread.Sleep(1);
        }

        worker.Join(TimeSpan.FromSeconds(1));

        Assert.Null(error);
        Assert.False(worker.IsAlive);
        Assert.Equal(42, result);
        Assert.Equal(mainThreadId, callbackThreadId);
    }

    [Fact]
    public void Invoke_FromMainThread_ExecutesSynchronously()
    {
        var dispatcher = new MainThreadDispatcher();
        var executed = false;

        var result = dispatcher.Invoke(() =>
        {
            executed = true;
            return 7;
        });

        Assert.True(executed);
        Assert.Equal(7, result);
        Assert.Equal(0, dispatcher.Pump());
    }

    [Fact]
    public void Invoke_PropagatesCallbackExceptionAndRemainsUsable()
    {
        var dispatcher = new MainThreadDispatcher();
        Exception? error = null;
        var worker = new Thread(() =>
        {
            try
            {
                dispatcher.Invoke<int>(() => throw new InvalidOperationException("boom"));
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        worker.Start();
        var pumpUntil = DateTime.UtcNow.AddSeconds(5);
        while (worker.IsAlive && DateTime.UtcNow < pumpUntil)
        {
            dispatcher.Pump();
            Thread.Sleep(1);
        }

        worker.Join(TimeSpan.FromSeconds(1));

        var invalidOperation = Assert.IsType<InvalidOperationException>(error);
        Assert.Equal("boom", invalidOperation.Message);

        var executed = false;
        dispatcher.Post(() => executed = true);
        Assert.Equal(1, dispatcher.Pump());
        Assert.True(executed);
    }

    [Fact]
    public void Invoke_FromWorker_TimesOutWhenMainThreadNeverPumps()
    {
        var dispatcher = new MainThreadDispatcher(TimeSpan.FromMilliseconds(50));
        Exception? error = null;
        var worker = new Thread(() =>
        {
            try
            {
                dispatcher.Invoke(() => 1);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        worker.Start();

        Assert.True(worker.Join(TimeSpan.FromSeconds(5)));
        Assert.IsType<TimeoutException>(error);
    }

    [Fact]
    public void Invoke_CallbackAlreadyStartedBeforeTimeout_WaitsForCompletionAndReturnsResult()
    {
        var dispatcher = new MainThreadDispatcher(TimeSpan.FromMilliseconds(50));
        using var started = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        var result = 0;
        var completed = false;
        Exception? error = null;
        var worker = new Thread(() =>
        {
            try
            {
                result = dispatcher.Invoke(() =>
                {
                    started.Set();
                    release.Wait();
                    completed = true;
                    return 42;
                });
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        var releaser = new Thread(() =>
        {
            started.Wait(TimeSpan.FromSeconds(5));
            Thread.Sleep(150);
            release.Set();
        });

        worker.Start();
        releaser.Start();
        var pumpUntil = DateTime.UtcNow.AddSeconds(5);
        while (worker.IsAlive && DateTime.UtcNow < pumpUntil)
        {
            dispatcher.Pump();
            Thread.Sleep(1);
        }

        worker.Join(TimeSpan.FromSeconds(1));
        releaser.Join(TimeSpan.FromSeconds(1));

        Assert.Null(error);
        Assert.False(worker.IsAlive);
        Assert.Equal(42, result);
        Assert.True(completed);
    }

    [Fact]
    public void Invoke_TimedOutBeforeExecution_PreventsCallbackFromRunningWhenPumpedLater()
    {
        var dispatcher = new MainThreadDispatcher(TimeSpan.FromMilliseconds(50));
        var executed = false;
        Exception? error = null;
        var worker = new Thread(() =>
        {
            try
            {
                dispatcher.Invoke(() =>
                {
                    executed = true;
                    return 1;
                });
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        worker.Start();

        Assert.True(worker.Join(TimeSpan.FromSeconds(5)));
        Assert.IsType<TimeoutException>(error);

        dispatcher.Pump();
        Assert.False(executed);
    }

    [Fact]
    public void Stop_FailsACallThatIsWaitingForATick_AtOnce_AndNeverRunsIt()
    {
        // The timeout is far away: only the stop can end the wait within the test.
        var dispatcher = new MainThreadDispatcher(TimeSpan.FromMinutes(5));
        using var asking = new ManualResetEventSlim();
        var executed = false;
        Exception? error = null;
        var worker = new Thread(() =>
        {
            try
            {
                asking.Set();
                dispatcher.Invoke(() => executed = true);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        worker.Start();
        Assert.True(asking.Wait(TimeSpan.FromSeconds(10)));
        Thread.Sleep(50);

        dispatcher.Stop();

        Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
        var stopped = Assert.IsType<InvalidOperationException>(error);
        Assert.Equal("The plugin is unloading; FM is not called any more.", stopped.Message);
        Assert.Equal(0, dispatcher.Pump());
        Assert.False(executed);
    }

    [Fact]
    public void Invoke_AfterStop_FailsAtOnce_OnAWorkerAndOnTheMainThread()
    {
        var dispatcher = new MainThreadDispatcher(TimeSpan.FromMinutes(5));
        var executed = 0;
        Exception? error = null;
        dispatcher.Stop();

        var worker = new Thread(() =>
        {
            try
            {
                dispatcher.Invoke(() => executed++);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        worker.Start();

        Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
        Assert.IsType<InvalidOperationException>(error);
        Assert.Throws<InvalidOperationException>(() => dispatcher.Invoke(() => executed++));
        Assert.Equal(0, executed);
    }

    [Fact]
    public void Stop_DropsPostedWork_BeforeAndAfter()
    {
        var dispatcher = new MainThreadDispatcher();
        var executed = 0;
        dispatcher.Post(() => executed++);

        dispatcher.Stop();
        dispatcher.Post(() => executed++);

        Assert.Equal(0, dispatcher.Pump());
        Assert.Equal(0, executed);
    }

    [Fact]
    public void Stop_Twice_IsHarmless()
    {
        var dispatcher = new MainThreadDispatcher();

        dispatcher.Stop();
        dispatcher.Stop();

        Assert.Equal(0, dispatcher.Pump());
    }

    [Fact]
    public void Post_NullAction_Throws()
    {
        var dispatcher = new MainThreadDispatcher();
        Assert.Throws<ArgumentNullException>(() => dispatcher.Post(null!));
    }
}
