using System;
using System.Collections.Generic;
using System.Threading;

namespace FmManagerRp.Adapter.Interop;

/// <summary>
/// Reads properties from the game the way its own UI does: register a node under a key of the
/// plugin's own, open a channel on it for one property of one object, and take what FM sends for
/// that key. A read watches its channels until they go quiet and then closes them; a watch keeps
/// its channels open, reports every value, and can write through them, as a bound control does.
/// </summary>
/// <remarks>
/// A read spans game ticks. <see cref="Begin"/> and <see cref="Watch"/> may be called from any
/// thread and only queue; <see cref="Tick"/> and <see cref="Deliver"/> run on the game's main
/// thread, from the hooks on FM's interop subsystem. The plugin never pumps FM's requests or
/// replies itself. The pattern and its timing are ported from the reads ValueScout and Sensible
/// Shortlists proved against FM27.
/// </remarks>
internal sealed class ChannelReader
{
    // The UI's keys are hashes of binding paths. The plugin counts up from "FMRP" instead.
    private const ulong KeyPrefix = 0x464D_5250_0000_0000UL;

    private const string Abandoned = "The read was abandoned because the plugin is unloading.";

    private readonly IChannelGateway _gateway;
    private readonly Func<TimeSpan> _clock;
    private readonly ChannelTiming _timing;
    private readonly object _gate = new();
    private readonly Queue<Channel> _queued = new();
    private readonly Queue<(Channel Channel, InteropValue Value)> _writes = new();
    private readonly Dictionary<ulong, Channel> _byKey = new();
    private List<Channel> _open = new();
    private ulong _lastKey;
    private bool _abandoned;

    public ChannelReader(IChannelGateway gateway, Func<TimeSpan> clock, ChannelTiming? timing = null)
    {
        _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _timing = timing ?? ChannelTiming.Default;
    }

    /// <summary>
    /// Queues a read of every request. The answers keep the order of the requests. A read begun
    /// after the reader was abandoned is answered at once, as failed.
    /// </summary>
    public PendingChannelRead Begin(IReadOnlyList<ChannelRequest> requests)
    {
        ArgumentNullException.ThrowIfNull(requests);
        var read = new PendingChannelRead(requests.Count);
        Queue(requests, read);
        return read;
    }

    /// <summary>
    /// Opens a channel for every request and keeps it open. <paramref name="onUpdate"/> is called
    /// on the game's main thread for every value FM sends and once for a channel that cannot be
    /// opened.
    /// </summary>
    public ChannelWatch Watch(IReadOnlyList<ChannelRequest> requests, Action<ChannelUpdate> onUpdate)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(onUpdate);
        var watch = new ChannelWatch(this, onUpdate);
        watch.Channels = Queue(requests, watch);
        return watch;
    }

    /// <summary>True while a channel of the plugin's own is open under this key.</summary>
    public bool Expects(ulong key) => Expects(key, out _);

    /// <summary>As <see cref="Expects(ulong)"/>, and whether the channel wants FM's own copy of the value.</summary>
    public bool Expects(ulong key, out bool keepNative)
    {
        lock (_gate)
        {
            var expected = _byKey.TryGetValue(key, out var channel);
            keepNative = expected && channel!.Request.KeepNative;
            return expected;
        }
    }

    /// <summary>Takes a value FM sent for one of the plugin's channels. Other keys are ignored.</summary>
    public void Deliver(ulong key, InteropValue value, object? native = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        Channel? channel;
        lock (_gate)
        {
            if (!_byKey.TryGetValue(key, out channel) || channel.Owner.IsCancelled)
            {
                return;
            }

            channel.Answered = true;
            channel.LastUpdate = _clock();

            // FM's first answer can be null with the value following, so a null never replaces one.
            if (value is not InteropNullValue)
            {
                channel.Value = value;
                channel.Native = native;
            }
        }

        channel.Owner.Updated(channel.Index, value);
    }

    /// <summary>Settles the channels that have gone quiet, opens the next queued ones, and makes the queued writes.</summary>
    public void Tick()
    {
        lock (_gate)
        {
            var now = _clock();
            SettleOpenChannels(now);
            OpenQueuedChannels(now);
            MakeQueuedWrites();
        }
    }

    /// <summary>
    /// Fails every pending read and takes no more work, because no tick comes after the plugin
    /// unloads: a read begun afterwards is answered at once, and a watch opens nothing.
    /// </summary>
    /// <param name="releaseChannels">
    /// Whether the open channels are closed in FM as well, which only the game's main thread may
    /// do. From any other thread FM keeps them until the game ends.
    /// </param>
    public void Abandon(bool releaseChannels)
    {
        lock (_gate)
        {
            _abandoned = true;
            foreach (var channel in _open)
            {
                if (releaseChannels)
                {
                    Close(channel);
                }

                channel.Owner.Completed(channel.Index, ChannelAnswer.Failed(Abandoned));
            }

            _open = new List<Channel>();
            _byKey.Clear();
            _writes.Clear();
            while (_queued.TryDequeue(out var queued))
            {
                queued.Owner.Completed(queued.Index, ChannelAnswer.Failed(Abandoned));
            }
        }
    }

    internal void QueueWrite(Channel channel, InteropValue value)
    {
        lock (_gate)
        {
            if (!_abandoned)
            {
                _writes.Enqueue((channel, value));
            }
        }
    }

    private Channel[] Queue(IReadOnlyList<ChannelRequest> requests, IChannelOwner owner)
    {
        var channels = new Channel[requests.Count];
        lock (_gate)
        {
            for (var index = 0; index < requests.Count; index++)
            {
                channels[index] = new Channel(owner, index, requests[index]);
                if (!_abandoned)
                {
                    _queued.Enqueue(channels[index]);
                }
            }

            // A watch is told what FM sends on the game's thread and so is told nothing here; a
            // read is waited for by the thread that asked, which must not wait for a tick.
            if (_abandoned && owner.Settles)
            {
                foreach (var channel in channels)
                {
                    owner.Completed(channel.Index, ChannelAnswer.Failed(Abandoned));
                }
            }
        }

        return channels;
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
            channel.State = ChannelState.Closed;
            Close(channel);
            channel.Owner.Completed(channel.Index, answer);
        }

        _open = stillOpen;
    }

    private ChannelAnswer? Settle(Channel channel, TimeSpan now)
    {
        if (channel.Owner.IsCancelled)
        {
            return ChannelAnswer.Failed("The read was cancelled.");
        }

        if (!channel.Owner.Settles)
        {
            return null;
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
                ? ChannelAnswer.Of(channel.Value, channel.Native)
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
            channel.State = ChannelState.Closed;
            if (channel.Owner.IsCancelled)
            {
                channel.Owner.Completed(channel.Index, ChannelAnswer.Failed("The read was cancelled."));
                continue;
            }

            var request = channel.Request;
            uint propertyId;
            try
            {
                if (!_gateway.TryResolveProperty(request.Target, request.Property, out propertyId))
                {
                    channel.Owner.Completed(
                        channel.Index,
                        ChannelAnswer.UnknownProperty(request.Property, request.Target.TypeName));
                    continue;
                }
            }
            catch (Exception exception)
            {
                // The channel is already off the queue: left without an answer, its owner would
                // wait out its timeout, and the exception would end the tick for everyone behind it.
                channel.Owner.Completed(
                    channel.Index,
                    ChannelAnswer.Failed($"FM could not resolve '{request.Property}': {GameFailure.Reason(exception)}"));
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
                channel.Owner.Completed(
                    channel.Index,
                    ChannelAnswer.Failed($"FM could not open '{request.Property}': {GameFailure.Reason(exception)}"));
                continue;
            }

            channel.State = ChannelState.Open;
            _open.Add(channel);
            _byKey[channel.Key] = channel;
        }
    }

    private void MakeQueuedWrites()
    {
        // A write waits for its channel to open; a write to a channel that will never open is dropped.
        for (var remaining = _writes.Count; remaining > 0; remaining--)
        {
            var (channel, value) = _writes.Dequeue();
            if (channel.Owner.IsCancelled || channel.State == ChannelState.Closed)
            {
                continue;
            }

            if (channel.State == ChannelState.Queued)
            {
                _writes.Enqueue((channel, value));
                continue;
            }

            try
            {
                _gateway.WriteChannel(channel.Key, value);
            }
            catch (Exception exception)
            {
                channel.Owner.Completed(
                    channel.Index,
                    ChannelAnswer.Failed($"FM did not take the value for '{channel.Request.Property}': {GameFailure.Reason(exception)}"));
            }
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

    internal enum ChannelState
    {
        Queued = 0,
        Open = 1,
        Closed = 2,
    }

    /// <summary>What owns a channel: a read that settles, or a watch that stays open.</summary>
    internal interface IChannelOwner
    {
        bool IsCancelled { get; }

        bool Settles { get; }

        void Updated(int index, InteropValue value);

        void Completed(int index, ChannelAnswer answer);
    }

    internal sealed class Channel
    {
        public Channel(IChannelOwner owner, int index, ChannelRequest request)
        {
            Owner = owner;
            Index = index;
            Request = request ?? throw new ArgumentNullException(nameof(request));
        }

        public IChannelOwner Owner { get; }

        public int Index { get; }

        public ChannelRequest Request { get; }

        public ChannelState State { get; set; }

        public ulong Key { get; set; }

        public TimeSpan OpenedAt { get; set; }

        public TimeSpan LastUpdate { get; set; }

        public bool Answered { get; set; }

        public InteropValue? Value { get; set; }

        public object? Native { get; set; }
    }
}

/// <summary>A read in flight. The caller waits on it away from the game's main thread.</summary>
internal sealed class PendingChannelRead : ChannelReader.IChannelOwner, IDisposable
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

    bool ChannelReader.IChannelOwner.Settles => true;

    /// <summary>The answers, in request order. Complete once <see cref="IsCompleted"/> is true.</summary>
    public IReadOnlyList<ChannelAnswer> Answers => _answers;

    public bool Wait(TimeSpan timeout) => _done.Wait(timeout);

    /// <summary>Asks the reader to drop the read; its channels are closed on the next tick.</summary>
    public void Cancel() => Volatile.Write(ref _cancelled, 1);

    public void Dispose() => _done.Dispose();

    void ChannelReader.IChannelOwner.Updated(int index, InteropValue value)
    {
    }

    void ChannelReader.IChannelOwner.Completed(int index, ChannelAnswer answer)
    {
        _answers[index] = answer;
        if (Interlocked.Decrement(ref _remaining) == 0)
        {
            _done.Set();
        }
    }
}

/// <summary>
/// Channels kept open until closed: every value FM sends is reported, and a value can be written
/// through a channel, which is how FM's own text boxes reach the simulation.
/// </summary>
internal sealed class ChannelWatch : ChannelReader.IChannelOwner
{
    private readonly ChannelReader _reader;
    private readonly Action<ChannelUpdate> _onUpdate;
    private int _closed;

    internal ChannelWatch(ChannelReader reader, Action<ChannelUpdate> onUpdate)
    {
        _reader = reader;
        _onUpdate = onUpdate;
    }

    internal IReadOnlyList<ChannelReader.Channel> Channels { get; set; } = Array.Empty<ChannelReader.Channel>();

    public bool IsClosed => Volatile.Read(ref _closed) != 0;

    bool ChannelReader.IChannelOwner.IsCancelled => IsClosed;

    bool ChannelReader.IChannelOwner.Settles => false;

    /// <summary>Queues a value to be written through the channel of the request at <paramref name="index"/>.</summary>
    public void Write(int index, InteropValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!IsClosed)
        {
            _reader.QueueWrite(Channels[index], value);
        }
    }

    /// <summary>Releases the channels on the next tick. Values that arrive later are dropped.</summary>
    public void Close() => Volatile.Write(ref _closed, 1);

    void ChannelReader.IChannelOwner.Updated(int index, InteropValue value) =>
        Report(new ChannelUpdate(index, value is InteropNullValue ? ChannelAnswer.Null : ChannelAnswer.Of(value)));

    void ChannelReader.IChannelOwner.Completed(int index, ChannelAnswer answer)
    {
        // A channel that closes because the watch closed is not news.
        if (!IsClosed)
        {
            Report(new ChannelUpdate(index, answer));
        }
    }

    // A listener that throws must not stop the reader or reach the game.
    private void Report(ChannelUpdate update)
    {
        try
        {
            _onUpdate(update);
        }
        catch (Exception)
        {
            // The listener's failure is its own.
        }
    }
}
