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
    private volatile bool _disposed;

    public SerialWorker(string name, Action<Exception>? onFailure = null)
    {
        _onFailure = onFailure ?? (_ => { });
        _thread = new Thread(Work) { IsBackground = true, Name = name };
        _thread.Start();
    }

    public void Run(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (_disposed)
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

    /// <summary>Stops taking work, lets the work already queued finish, and ends the thread.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _queue.CompleteAdding();
        if (Thread.CurrentThread != _thread)
        {
            _thread.Join(TimeSpan.FromSeconds(5));
        }

        _queue.Dispose();
    }

    private void Work()
    {
        try
        {
            foreach (var work in _queue.GetConsumingEnumerable())
            {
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
        catch (ObjectDisposedException)
        {
            // Disposed after the join timed out; nothing is left to run.
        }
    }
}
