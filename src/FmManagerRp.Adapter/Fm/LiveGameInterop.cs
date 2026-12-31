using System;
using System.Collections.Generic;
using System.Linq;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Threading;

namespace FmManagerRp.Adapter.Fm;

/// <summary>
/// The running game behind <see cref="IGameInterop"/>. Calls into FM are made on its main thread:
/// direct calls through the dispatcher, reads through the channel reader that the interop host
/// ticks. A read therefore waits across game ticks and refuses to wait on the main thread, where
/// it could never be answered.
/// </summary>
internal sealed class LiveGameInterop : IGameInterop
{
    // A channel settles within the reader's cap once opened; the rest is room for a busy game.
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(20);

    private readonly FmInteropHost _host;
    private readonly IMainThreadDispatcher _dispatcher;

    public LiveGameInterop(FmInteropHost host, IMainThreadDispatcher dispatcher)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    public GameRead ReadGame()
    {
        try
        {
            var game = _dispatcher.Invoke(_host.Gateway.TryDescribeGame);
            return game is null
                ? GameRead.Failed("No game is open in FM.")
                : GameRead.Of(game);
        }
        catch (Exception exception)
        {
            return GameRead.Failed($"FM's running game could not be read: {Reason(exception)}");
        }
    }

    public IReadOnlyList<ChannelAnswer> Read(IReadOnlyList<ChannelRequest> requests)
    {
        ArgumentNullException.ThrowIfNull(requests);
        if (_dispatcher.IsMainThread)
        {
            return AllFailed(requests, "A read cannot wait for FM on FM's own main thread.");
        }

        using var read = _host.Reader.Begin(requests);
        if (read.Wait(ReadTimeout))
        {
            return read.Answers.ToArray();
        }

        // The game stopped ticking, for example while it loads. The reader releases the channels
        // when it next ticks.
        read.Cancel();
        return AllFailed(requests, "FM did not answer in time.");
    }

    public IGameWatch Watch(IReadOnlyList<ChannelRequest> requests, Action<ChannelUpdate> onUpdate) =>
        new Watched(_host.Reader.Watch(requests, onUpdate));

    public InteropResult SendEvent(uint eventId, FmReference target)
    {
        ArgumentNullException.ThrowIfNull(target);
        try
        {
            return _dispatcher.Invoke(() =>
            {
                _host.Gateway.SendEvent(eventId, target);
                return InteropResult.Ok;
            });
        }
        catch (Exception exception)
        {
            return InteropResult.Failed($"FM did not take event {eventId}: {Reason(exception)}");
        }
    }

    private static IReadOnlyList<ChannelAnswer> AllFailed(IReadOnlyList<ChannelRequest> requests, string error) =>
        requests.Select(_ => ChannelAnswer.Failed(error)).ToArray();

    private static string Reason(Exception exception) => (exception.InnerException ?? exception).Message;

    private sealed class Watched : IGameWatch
    {
        private readonly ChannelWatch _watch;

        public Watched(ChannelWatch watch) => _watch = watch;

        public void Write(int index, InteropValue value) => _watch.Write(index, value);

        public void Dispose() => _watch.Close();
    }
}
