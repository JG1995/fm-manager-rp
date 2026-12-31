using System;
using System.Collections.Concurrent;
using System.Threading;

namespace FmManagerRp.Adapter.Threading;

/// <summary>Runs work away from the game's main thread.</summary>
public interface IBackgroundRunner
{
    void Run(Action work);
}

/// <summary>
/// One background thread that runs queued work in order. A live read waits across game ticks and
/// cannot wait on the game's main thread, so everything that reads FM is run here; one thread
/// keeps the operations of one selector in the order the user caused them.
/// </summary>
public sealed class SerialWorker : IBackgroundRunner, IDisposable
{
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Action<Exception> _onFailure;
    private readonly Thread _thread;
    private int _disposed;

    public SerialWorker(string name, Action<Exception>? onFailure = null)
    {
        _onFailure = onFailure ?? (_ => { });
        _thread = new Thread(Work) { IsBackground = true, Name = name };
        _thread.Start();
    }

    private bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    public void Run(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (IsDisposed)
        {
            return;
        }

        try
        {
            _queue.Add(work);
        }
        catch (InvalidOperationException)
        {
            // Disposed between the check and the add; the work is dropped with the worker.
        }
    }

    /// <summary>
    /// Stops the worker without waiting for it. Work that has not started is dropped. The work that
    /// is running is left to end on its own, because it may be waiting for a game tick that the
    /// caller is holding up; the thread ends after it.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _queue.CompleteAdding();
        }
    }

    private void Work()
    {
        try
        {
            // The queue is read to its end, which comes once the worker is disposed.
            foreach (var work in _queue.GetConsumingEnumerable())
            {
                if (IsDisposed)
                {
                    continue;
                }

                try
                {
                    work();
                }
                catch (Exception exception)
                {
                    // One failed operation must not end the thread that runs the others.
                    try
                    {
                        _onFailure(exception);
                    }
                    catch (Exception)
                    {
                        // A failing reporter has nowhere left to report to.
                    }
                }
            }
        }
        finally
        {
            // Only this thread lets go of the queue, and only after its last read of it, so work
            // that is still running when the worker is disposed never meets a disposed queue.
            _queue.Dispose();
        }
    }
}
