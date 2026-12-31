using System;
using System.Collections.Generic;
using System.Linq;
using FmManagerRp.Adapter.Interop;

namespace FmManagerRp.Tests.TestSupport;

/// <summary>
/// The running game, scripted: a test says what each property of each object answers, pushes
/// values on watched channels as FM would, and reads back what was asked, written and sent.
/// A property nobody scripted is unanswered, as when FM stays silent.
/// </summary>
internal sealed class FakeGameInterop : IGameInterop
{
    private static readonly uint Kind = FourCharacterCode.Of("110 ");
    private static readonly uint Session = FourCharacterCode.Of("Guid");

    [ThreadStatic]
    private static int t_watchCallbackDepth;

    private readonly object _gate = new();
    private readonly Dictionary<(FmReference Target, string Property), ChannelAnswer> _answers = new();
    private readonly List<IReadOnlyList<ChannelRequest>> _reads = new();
    private readonly List<FakeGameWatch> _watches = new();
    private readonly List<(uint EventId, FmReference Target)> _events = new();
    private readonly List<string> _callsFromWatchCallbacks = new();

    /// <summary>The game a test starts with: a game reference in session 7001.</summary>
    public static FmReference DefaultGame { get; } = FmReference.Create("FM.UI.GameReference", (Kind, 54), (Session, 7001));

    public GameRead Game { get; set; } = GameRead.Of(DefaultGame);

    public InteropResult EventResult { get; set; } = InteropResult.Ok;

    /// <summary>Runs when a watched channel is written to, so a test can answer as FM would.</summary>
    public Action<FakeGameWatch, string, InteropValue>? OnWrite { get; set; }

    /// <summary>Called when a watch is opened, so a test can let FM answer the opening itself.</summary>
    public Action<FakeGameWatch>? OnWatch { get; set; }

    /// <summary>Runs when a batch is read, before it is answered, so a test can act while the read is under way.</summary>
    public Action<IReadOnlyList<ChannelRequest>>? OnRead { get; set; }

    /// <summary>Runs when an event is sent, so a test can let FM react to it as it would.</summary>
    public Action<uint, FmReference>? OnEvent { get; set; }

    /// <summary>Every batch that was read, in order.</summary>
    public IReadOnlyList<IReadOnlyList<ChannelRequest>> Reads => Snapshot(_reads);

    public IReadOnlyList<FakeGameWatch> Watches => Snapshot(_watches);

    public IReadOnlyList<(uint EventId, FmReference Target)> Events => Snapshot(_events);

    /// <summary>Calls made into the game from inside a watch callback, where the game's own thread would be blocked.</summary>
    public IReadOnlyList<string> CallsFromWatchCallbacks => Snapshot(_callsFromWatchCallbacks);

    public void Answer(FmReference target, string property, InteropValue value) =>
        Answer(target, property, value is InteropNullValue ? ChannelAnswer.Null : ChannelAnswer.Of(value));

    public void Answer(FmReference target, string property, ChannelAnswer answer)
    {
        lock (_gate)
        {
            _answers[(target, property)] = answer;
        }
    }

    public GameRead ReadGame()
    {
        NoteCall(nameof(ReadGame));
        return Game;
    }

    public IReadOnlyList<ChannelAnswer> Read(IReadOnlyList<ChannelRequest> requests)
    {
        NoteCall(nameof(Read));
        OnRead?.Invoke(requests);
        lock (_gate)
        {
            _reads.Add(requests.ToArray());
            return requests
                .Select(request => _answers.TryGetValue((request.Target, request.Property), out var answer)
                    ? answer
                    : ChannelAnswer.Unanswered(request.Property))
                .ToArray();
        }
    }

    public IGameWatch Watch(IReadOnlyList<ChannelRequest> requests, Action<ChannelUpdate> onUpdate)
    {
        NoteCall(nameof(Watch));
        var watch = new FakeGameWatch(this, requests.ToArray(), onUpdate);
        lock (_gate)
        {
            _watches.Add(watch);
        }

        OnWatch?.Invoke(watch);
        return watch;
    }

    public InteropResult SendEvent(uint eventId, FmReference target)
    {
        NoteCall(nameof(SendEvent));
        lock (_gate)
        {
            _events.Add((eventId, target));
        }

        OnEvent?.Invoke(eventId, target);
        return EventResult;
    }

    internal static void RunWatchCallback(Action callback)
    {
        t_watchCallbackDepth++;
        try
        {
            callback();
        }
        finally
        {
            t_watchCallbackDepth--;
        }
    }

    private void NoteCall(string call)
    {
        if (t_watchCallbackDepth > 0)
        {
            lock (_gate)
            {
                _callsFromWatchCallbacks.Add(call);
            }
        }
    }

    private T[] Snapshot<T>(List<T> list)
    {
        lock (_gate)
        {
            return list.ToArray();
        }
    }
}

/// <summary>Channels a test keeps open in place of FM: it records the writes and delivers the values.</summary>
internal sealed class FakeGameWatch : IGameWatch
{
    private readonly FakeGameInterop _owner;
    private readonly Action<ChannelUpdate> _onUpdate;
    private readonly object _gate = new();
    private readonly List<(string Property, InteropValue Value)> _writes = new();
    private bool _disposed;

    public FakeGameWatch(FakeGameInterop owner, IReadOnlyList<ChannelRequest> requests, Action<ChannelUpdate> onUpdate)
    {
        _owner = owner;
        Requests = requests;
        _onUpdate = onUpdate;
    }

    public IReadOnlyList<ChannelRequest> Requests { get; }

    public FmReference Target => Requests[0].Target;

    public bool IsDisposed
    {
        get
        {
            lock (_gate)
            {
                return _disposed;
            }
        }
    }

    public IReadOnlyList<(string Property, InteropValue Value)> Writes
    {
        get
        {
            lock (_gate)
            {
                return _writes.ToArray();
            }
        }
    }

    /// <summary>As the real watch does, a write after the watch closed is dropped.</summary>
    public void Write(int index, InteropValue value)
    {
        var property = Requests[index].Property;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _writes.Add((property, value));
        }

        _owner.OnWrite?.Invoke(this, property, value);
    }

    /// <summary>Delivers a value on the channel of <paramref name="property"/>, as FM does on its main thread.</summary>
    public void Deliver(string property, InteropValue value) =>
        Deliver(property, value is InteropNullValue ? ChannelAnswer.Null : ChannelAnswer.Of(value));

    /// <summary>Delivers a value, or the reason a channel could not be opened. Dropped once the watch is closed.</summary>
    public void Deliver(string property, ChannelAnswer answer)
    {
        if (IsDisposed)
        {
            return;
        }

        var index = Requests.Select((request, position) => (request, position))
            .Single(entry => entry.request.Property == property)
            .position;
        FakeGameInterop.RunWatchCallback(() => _onUpdate(new ChannelUpdate(index, answer)));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
        }
    }
}
