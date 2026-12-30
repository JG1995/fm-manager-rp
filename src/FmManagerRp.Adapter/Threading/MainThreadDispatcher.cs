using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace FmManagerRp.Adapter.Threading;

public sealed class MainThreadDispatcher : IMainThreadDispatcher
{
    private readonly int _mainThreadId;
    private readonly TimeSpan _invokeTimeout;
    private readonly object _gate = new();
    private readonly Queue<Action> _queue = new();

    public MainThreadDispatcher(TimeSpan? invokeTimeout = null)
    {
        _mainThreadId = Environment.CurrentManagedThreadId;
        _invokeTimeout = invokeTimeout ?? TimeSpan.FromSeconds(5);
    }

    public bool IsMainThread => Environment.CurrentManagedThreadId == _mainThreadId;

    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        lock (_gate)
        {
            _queue.Enqueue(action);
        }
    }

    public T Invoke<T>(Func<T> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        if (IsMainThread)
        {
            return callback();
        }

        var call = new PendingCall<T>(callback);
        lock (_gate)
        {
            _queue.Enqueue(call.Run);
        }

        if (!call.Wait(_invokeTimeout))
        {
            call.Cancel();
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

            action = _queue.Dequeue();
            return true;
        }
    }

    private sealed class PendingCall<T>
    {
        private readonly Func<T> _callback;
        private readonly TaskCompletionSource<T> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _cancelled;

        public PendingCall(Func<T> callback)
        {
            _callback = callback;
        }

        public void Run()
        {
            if (Volatile.Read(ref _cancelled) != 0)
            {
                return;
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

        public void Cancel() => Interlocked.Exchange(ref _cancelled, 1);

        public T GetResult() => _completion.Task.GetAwaiter().GetResult();
    }
}
