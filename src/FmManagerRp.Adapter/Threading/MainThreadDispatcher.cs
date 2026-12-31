using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace FmManagerRp.Adapter.Threading;

public sealed class MainThreadDispatcher : IMainThreadDispatcher
{
    private const string Stopped = "The plugin is unloading; FM is not called any more.";

    private volatile int _mainThreadId;
    private volatile bool _stopped;
    private readonly TimeSpan _invokeTimeout;
    private readonly object _gate = new();
    private readonly Queue<(Action Run, Action? Abandon)> _queue = new();

    public MainThreadDispatcher(TimeSpan? invokeTimeout = null)
    {
        _mainThreadId = Environment.CurrentManagedThreadId;
        _invokeTimeout = invokeTimeout ?? TimeSpan.FromSeconds(5);
    }

    public bool IsMainThread => Environment.CurrentManagedThreadId == _mainThreadId;

    /// <summary>
    /// Makes the calling thread the main thread. The plugin is loaded before FM's interop layer
    /// ticks, and the thread that ticks is the one FM must be called on, so the first tick binds it.
    /// </summary>
    public void BindToCurrentThread() => _mainThreadId = Environment.CurrentManagedThreadId;

    /// <summary>
    /// Ends the dispatcher when the plugin unloads. No tick pumps it afterwards, so nothing may
    /// wait for one: a call that is waiting fails at once, as does every later
    /// <see cref="Invoke{T}"/>, and posted work is dropped. May be called from any thread.
    /// </summary>
    public void Stop()
    {
        (Action Run, Action? Abandon)[] dropped;
        lock (_gate)
        {
            _stopped = true;
            dropped = _queue.ToArray();
            _queue.Clear();
        }

        foreach (var (_, abandon) in dropped)
        {
            abandon?.Invoke();
        }
    }

    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        lock (_gate)
        {
            if (!_stopped)
            {
                _queue.Enqueue((action, null));
            }
        }
    }

    public T Invoke<T>(Func<T> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        if (IsMainThread)
        {
            return _stopped ? throw new InvalidOperationException(Stopped) : callback();
        }

        var call = new PendingCall<T>(callback);
        lock (_gate)
        {
            if (_stopped)
            {
                throw new InvalidOperationException(Stopped);
            }

            _queue.Enqueue((call.Run, () => call.Abandon(new InvalidOperationException(Stopped))));
        }

        if (!call.Wait(_invokeTimeout) && call.Cancel())
        {
            throw new TimeoutException("The main-thread dispatch did not complete before the timeout.");
        }

        return call.GetResult();
    }

    public int Pump()
    {
        if (!IsMainThread)
        {
            throw new InvalidOperationException("The main-thread dispatcher can only be pumped on its main thread.");
        }

        var executed = 0;
        while (TryDequeue(out var action))
        {
            action();
            executed++;
        }

        return executed;
    }

    private bool TryDequeue(out Action action)
    {
        lock (_gate)
        {
            if (_queue.Count == 0)
            {
                action = null!;
                return false;
            }

            action = _queue.Dequeue().Run;
            return true;
        }
    }

    private sealed class PendingCall<T>
    {
        private readonly Func<T> _callback;
        private readonly TaskCompletionSource<T> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly object _stateGate = new();
        private PendingState _state = PendingState.Pending;

        public PendingCall(Func<T> callback)
        {
            _callback = callback;
        }

        public void Run()
        {
            lock (_stateGate)
            {
                if (_state != PendingState.Pending)
                {
                    return;
                }

                _state = PendingState.Started;
            }

            try
            {
                _completion.SetResult(_callback());
            }
            catch (Exception exception)
            {
                _completion.SetException(exception);
            }
        }

        public bool Wait(TimeSpan timeout)
        {
            try
            {
                return _completion.Task.Wait(timeout);
            }
            catch (AggregateException)
            {
                return true;
            }
        }

        public bool Cancel()
        {
            lock (_stateGate)
            {
                if (_state != PendingState.Pending)
                {
                    return false;
                }

                _state = PendingState.Cancelled;
                return true;
            }
        }

        /// <summary>Ends the wait of a call that has not started with <paramref name="reason"/>; one that has started ends on its own.</summary>
        public void Abandon(Exception reason)
        {
            if (Cancel())
            {
                _completion.SetException(reason);
            }
        }

        public T GetResult() => _completion.Task.GetAwaiter().GetResult();

        private enum PendingState
        {
            Pending = 0,
            Started = 1,
            Cancelled = 2,
        }
    }
}
