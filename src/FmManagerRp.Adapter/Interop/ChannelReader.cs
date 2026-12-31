using System;
using System.Collections.Generic;
using System.Threading;

namespace FmManagerRp.Adapter.Interop;

/// <summary>
/// Reads properties from the game the way its own UI does: register a node under a key of the
/// plugin's own, open a channel on it for one property of one object, watch the values FM sends
/// for that key until the channel goes quiet, then close the channel and remove the node.
/// </summary>
/// <remarks>
/// A read spans game ticks. <see cref="Begin"/> may be called from any thread and only queues;
/// <see cref="Tick"/> and <see cref="Deliver"/> run on the game's main thread, from the hooks on
/// FM's interop subsystem. The plugin never pumps FM's requests or replies itself. The pattern and
/// its timing are ported from the reads ValueScout and Sensible Shortlists proved against FM27.
/// </remarks>
internal sealed class ChannelReader
{
    // The UI's keys are hashes of binding paths. The plugin counts up from "FMRP" instead.
    private const ulong KeyPrefix = 0x464D_5250_0000_0000UL;

    private readonly IChannelGateway _gateway;
    private readonly Func<TimeSpan> _clock;
    private readonly ChannelTiming _timing;
    private readonly object _gate = new();
    private readonly Queue<Channel> _queued = new();
    private readonly Dictionary<ulong, Channel> _byKey = new();
    private List<Channel> _open = new();
    private ulong _lastKey;

    public ChannelReader(IChannelGateway gateway, Func<TimeSpan> clock, ChannelTiming? timing = null)
    {
        _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _timing = timing ?? ChannelTiming.Default;
    }

    /// <summary>Queues a read of every request. The answers keep the order of the requests.</summary>
    public PendingChannelRead Begin(IReadOnlyList<ChannelRequest> requests)
    {
        ArgumentNullException.ThrowIfNull(requests);
        var read = new PendingChannelRead(requests.Count);
        lock (_gate)
        {
            for (var index = 0; index < requests.Count; index++)
            {
                _queued.Enqueue(new Channel(read, index, requests[index]));
            }
        }

        return read;
    }

    /// <summary>True while a channel of the plugin's own is open under this key.</summary>
    public bool Expects(ulong key)
    {
        lock (_gate)
        {
            return _byKey.ContainsKey(key);
        }
    }

    /// <summary>Takes a value FM sent for one of the plugin's channels. Other keys are ignored.</summary>
    public void Deliver(ulong key, InteropValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        lock (_gate)
        {
            if (!_byKey.TryGetValue(key, out var channel))
            {
                return;
            }

            channel.Answered = true;
            channel.LastUpdate = _clock();

            // FM's first answer can be null with the value following, so a null never replaces one.
            if (value is not InteropNullValue)
            {
                channel.Value = value;
            }
        }
    }

    /// <summary>Settles the channels that have gone quiet and opens the next queued ones.</summary>
    public void Tick()
    {
        lock (_gate)
        {
            var now = _clock();
            SettleOpenChannels(now);
            OpenQueuedChannels(now);
        }
    }

    /// <summary>Closes everything and fails every pending read. Used when the plugin unloads.</summary>
    public void Abandon()
    {
        lock (_gate)
        {
            foreach (var channel in _open)
            {
                Close(channel);
                channel.Answer(ChannelAnswer.Failed("The read was abandoned because the plugin is unloading."));
            }

            _open = new List<Channel>();
            _byKey.Clear();
            while (_queued.TryDequeue(out var queued))
            {
                queued.Answer(ChannelAnswer.Failed("The read was abandoned because the plugin is unloading."));
            }
        }
    }

    private void SettleOpenChannels(TimeSpan now)
    {
        if (_open.Count == 0)
        {
            return;
        }

        var stillOpen = new List<Channel>(_open.Count);
        foreach (var channel in _open)
        {
            var answer = Settle(channel, now);
            if (answer is null)
            {
                stillOpen.Add(channel);
                continue;
            }

            _byKey.Remove(channel.Key);
            Close(channel);
            channel.Answer(answer);
        }

        _open = stillOpen;
    }

    private ChannelAnswer? Settle(Channel channel, TimeSpan now)
    {
        if (channel.Read.IsCancelled)
        {
            return ChannelAnswer.Failed("The read was cancelled.");
        }

        var sinceOpened = now - channel.OpenedAt;
        if (!channel.Answered)
        {
            return sinceOpened >= _timing.Patience
                ? ChannelAnswer.Unanswered(channel.Request.Property)
                : null;
        }

        var quiet = now - channel.LastUpdate;
        if (channel.Value is not null)
        {
            return quiet >= _timing.Quiet || sinceOpened >= _timing.Longest
                ? ChannelAnswer.Of(channel.Value)
                : null;
        }

        return quiet >= _timing.NullQuiet || sinceOpened >= _timing.Longest
            ? ChannelAnswer.Null
            : null;
    }

    private void OpenQueuedChannels(TimeSpan now)
    {
        for (var taken = 0; taken < _timing.OpensPerTick && _queued.TryDequeue(out var channel); taken++)
        {
            if (channel.Read.IsCancelled)
            {
                channel.Answer(ChannelAnswer.Failed("The read was cancelled."));
                continue;
            }

            var request = channel.Request;
            if (!_gateway.TryResolveProperty(request.Target.TypeName, request.Property, out var propertyId))
            {
                channel.Answer(ChannelAnswer.UnknownProperty(request.Property, request.Target.TypeName));
                continue;
            }

            channel.Key = KeyPrefix | ++_lastKey;
            channel.OpenedAt = now;
            channel.LastUpdate = now;
            try
            {
                _gateway.OpenChannel(channel.Key, request.Target, propertyId);
            }
            catch (Exception exception)
            {
                // The node may have been registered before the open failed.
                Close(channel);
                channel.Answer(ChannelAnswer.Failed($"FM could not open '{request.Property}': {exception.Message}"));
                continue;
            }

            _open.Add(channel);
            _byKey[channel.Key] = channel;
        }
    }

    // A key the game refuses to release must not keep its read from finishing.
    private void Close(Channel channel)
    {
        try
        {
            _gateway.CloseChannel(channel.Key);
        }
        catch (Exception)
        {
            // Best effort: the channel or node may already be gone.
        }
    }

    private sealed class Channel
    {
        private readonly int _index;

        public Channel(PendingChannelRead read, int index, ChannelRequest request)
        {
            Read = read;
            _index = index;
            Request = request ?? throw new ArgumentNullException(nameof(request));
        }

        public PendingChannelRead Read { get; }

        public ChannelRequest Request { get; }

        public ulong Key { get; set; }

        public TimeSpan OpenedAt { get; set; }

        public TimeSpan LastUpdate { get; set; }

        public bool Answered { get; set; }

        public InteropValue? Value { get; set; }

        public void Answer(ChannelAnswer answer) => Read.SetAnswer(_index, answer);
    }
}

/// <summary>A read in flight. The caller waits on it away from the game's main thread.</summary>
internal sealed class PendingChannelRead : IDisposable
{
    private readonly ChannelAnswer[] _answers;
    private readonly ManualResetEventSlim _done = new();
    private int _remaining;
    private int _cancelled;

    public PendingChannelRead(int count)
    {
        _answers = new ChannelAnswer[count];
        _remaining = count;
        if (count == 0)
        {
            _done.Set();
        }
    }

    public bool IsCompleted => _done.IsSet;

    public bool IsCancelled => Volatile.Read(ref _cancelled) != 0;

    /// <summary>The answers, in request order. Complete once <see cref="IsCompleted"/> is true.</summary>
    public IReadOnlyList<ChannelAnswer> Answers => _answers;

    public bool Wait(TimeSpan timeout) => _done.Wait(timeout);

    /// <summary>Asks the reader to drop the read; its channels are closed on the next tick.</summary>
    public void Cancel() => Volatile.Write(ref _cancelled, 1);

    public void Dispose() => _done.Dispose();

    internal void SetAnswer(int index, ChannelAnswer answer)
    {
        _answers[index] = answer;
        if (Interlocked.Decrement(ref _remaining) == 0)
        {
            _done.Set();
        }
    }
}
