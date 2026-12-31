using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace FmManagerRp.Adapter.Interop;

/// <summary>
/// An optional, local record of what the plugin asked FM and what FM answered. It exists to settle
/// the interop facts that only a running game can confirm, and is off unless the user turns it on.
/// </summary>
internal interface IInteropTrace
{
    bool Enabled { get; }

    void Write(string line);
}

internal sealed class NoInteropTrace : IInteropTrace
{
    public static NoInteropTrace Instance { get; } = new();

    public bool Enabled => false;

    public void Write(string line)
    {
    }
}

/// <summary>Appends timestamped lines to a file. A trace that cannot be written is dropped, never thrown.</summary>
internal sealed class FileInteropTrace : IInteropTrace, IDisposable
{
    private readonly object _gate = new();
    private readonly Func<DateTimeOffset> _clock;
    private StreamWriter? _writer;

    public FileInteropTrace(string path, Func<DateTimeOffset>? clock = null)
    {
        _clock = clock ?? (() => DateTimeOffset.Now);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            _writer = new StreamWriter(path, append: true, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
            {
                AutoFlush = true,
            };
        }
        catch (Exception)
        {
            _writer = null;
        }
    }

    public bool Enabled => _writer is not null;

    public void Write(string line)
    {
        lock (_gate)
        {
            try
            {
                _writer?.WriteLine(_clock().ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + line);
            }
            catch (Exception)
            {
                // The disk is full or the file is gone; tracing stops, the game goes on.
                _writer = null;
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _writer?.Dispose();
            _writer = null;
        }
    }
}

/// <summary>Prints interop values compactly: enough to see a value's shape without copying a database.</summary>
internal static class InteropText
{
    private const int MaxText = 120;
    private const int MaxItems = 6;
    private const int MaxMembers = 24;

    public static string Describe(InteropValue? value) =>
        value switch
        {
            null => "<none>",
            InteropNullValue => "null",
            InteropStringValue text => "\"" + Shorten(text.Value) + "\"",
            InteropIntegerValue integer => integer.Value.ToString(CultureInfo.InvariantCulture),
            InteropFloatValue real => real.Value.ToString("R", CultureInfo.InvariantCulture),
            InteropBooleanValue boolean => boolean.Value ? "true" : "false",
            InteropReferenceValue reference => reference.Reference.ToString(),
            InteropOpaqueValue opaque => "<" + opaque.TypeName + " \"" + Shorten(opaque.Text) + "\">",
            InteropInvalidValue invalid => "<invalid: " + Shorten(invalid.Error) + ">",
            InteropListValue list => "list(" + list.TotalCount.ToString(CultureInfo.InvariantCulture) + ")["
                + string.Join(", ", list.Items.Take(MaxItems).Select(Describe))
                + (list.TotalCount > Math.Min(list.Items.Count, MaxItems) ? ", …" : string.Empty) + "]",
            InteropRecordValue record => "{"
                + string.Join(", ", record.Members.Take(MaxMembers).Select(member => member.Key + ": " + Describe(member.Value)))
                + (record.Members.Count > MaxMembers ? ", …" : string.Empty) + "}",
            _ => value.GetType().Name,
        };

    public static string Describe(ChannelAnswer answer) =>
        answer.Status switch
        {
            ChannelAnswerStatus.Value => Describe(answer.Value),
            ChannelAnswerStatus.Null => "null",
            _ => "<" + answer.Status + (answer.Error is null ? string.Empty : ": " + Shorten(answer.Error)) + ">",
        };

    private static string Shorten(string text) =>
        text.Length <= MaxText ? text : string.Concat(text.AsSpan(0, MaxText), "…");
}

/// <summary>Records every exchange with the game on its way through.</summary>
internal sealed class TracingGameInterop : IGameInterop
{
    private readonly IGameInterop _inner;
    private readonly IInteropTrace _trace;

    public TracingGameInterop(IGameInterop inner, IInteropTrace trace)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _trace = trace ?? throw new ArgumentNullException(nameof(trace));
    }

    public GameRead ReadGame()
    {
        var game = _inner.ReadGame();
        _trace.Write("GAME " + (game.Game?.ToString() ?? "<" + game.Error + ">"));
        return game;
    }

    public IReadOnlyList<ChannelAnswer> Read(IReadOnlyList<ChannelRequest> requests)
    {
        var answers = _inner.Read(requests);
        for (var index = 0; index < requests.Count; index++)
        {
            _trace.Write($"READ {requests[index].Target}.{requests[index].Property} = {InteropText.Describe(answers[index])}");
        }

        return answers;
    }

    public IGameWatch Watch(IReadOnlyList<ChannelRequest> requests, Action<ChannelUpdate> onUpdate)
    {
        foreach (var request in requests)
        {
            _trace.Write($"WATCH {request.Target}.{request.Property}");
        }

        var watch = _inner.Watch(requests, update =>
        {
            _trace.Write($"VALUE {requests[update.Index].Property} = {InteropText.Describe(update.Answer)}");
            onUpdate(update);
        });
        return new TracedWatch(watch, requests, _trace);
    }

    public InteropResult SendEvent(uint eventId, FmReference target)
    {
        var result = _inner.SendEvent(eventId, target);
        _trace.Write($"SEND {eventId.ToString(CultureInfo.InvariantCulture)} to {target}" + (result.Succeeded ? string.Empty : " <" + result.Error + ">"));
        return result;
    }

    private sealed class TracedWatch : IGameWatch
    {
        private readonly IGameWatch _inner;
        private readonly IReadOnlyList<ChannelRequest> _requests;
        private readonly IInteropTrace _trace;

        public TracedWatch(IGameWatch inner, IReadOnlyList<ChannelRequest> requests, IInteropTrace trace)
        {
            _inner = inner;
            _requests = requests;
            _trace = trace;
        }

        public void Write(int index, InteropValue value)
        {
            _trace.Write($"WRITE {_requests[index].Property} = {InteropText.Describe(value)}");
            _inner.Write(index, value);
        }

        public void Dispose()
        {
            _trace.Write("UNWATCH " + string.Join(", ", _requests.Select(request => request.Property)));
            _inner.Dispose();
        }
    }
}
