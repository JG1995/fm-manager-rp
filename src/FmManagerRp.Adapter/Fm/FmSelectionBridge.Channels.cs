using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;

namespace FmManagerRp.Adapter.Fm;

internal sealed partial class FmSelectionBridge
{
    private IReadOnlyDictionary<string, InteropValue> ReadProperties(
        object subsystem,
        object reference,
        IReadOnlyList<(uint Key, string Member)> targets)
    {
        var references = new[] { (0, reference) };
        var result = ReadPropertiesForReferences(subsystem, references, targets);
        return result.TryGetValue(0, out var values)
            ? values
            : new Dictionary<string, InteropValue>(StringComparer.Ordinal);
    }

    private IReadOnlyDictionary<int, Dictionary<string, InteropValue>> ReadPropertiesForReferences(
        object subsystem,
        IReadOnlyList<(int Index, object Reference)> references,
        IReadOnlyList<(uint Key, string Member)> targets)
    {
        var channels = new List<(ulong RawKey, object Key, int Index, string Member)>();
        var expected = new Dictionary<ulong, (int Index, string Member)>();
        foreach (var (index, _) in references)
        {
            foreach (var (propertyId, member) in targets)
            {
                var rawKey = KeyPrefix | (ulong)Interlocked.Increment(ref _channelCounter);
                channels.Add((rawKey, _types.NewKey(rawKey), index, member));
                expected[rawKey] = (index, member);
            }
        }

        var read = new ChannelRead(expected);
        var opened = false;
        try
        {
            Volatile.Write(ref _activeRead, read);
            opened = true;
            read.Start();
            foreach (var (rawKey, key, index, member) in channels)
            {
                var property = _types.NewPropertyId(targets.First(target => target.Member == member).Key);
                _types.AddNode.Invoke(subsystem, new[] { key, _types.NewDefaultKey(), property });
                var reference = references.First(reference => reference.Index == index).Reference;
                _types.OpenChannel.Invoke(subsystem, new[] { reference, property, key });
            }

            Pump(subsystem, read);
            var values = read.Snapshot();
            var grouped = new Dictionary<int, Dictionary<string, InteropValue>>();
            foreach (var pair in values)
            {
                if (!expected.TryGetValue(pair.Key, out var target))
                {
                    continue;
                }

                if (!grouped.TryGetValue(target.Index, out var members))
                {
                    members = new Dictionary<string, InteropValue>(StringComparer.Ordinal);
                    grouped[target.Index] = members;
                }

                members[target.Member] = pair.Value;
            }

            return grouped;
        }
        finally
        {
            Volatile.Write(ref _activeRead, null);
            if (opened)
            {
                foreach (var channel in channels)
                {
                    TryInvoke(_types.CloseChannel, subsystem, channel.Key);
                    TryInvoke(_types.RemoveNode, subsystem, channel.Key);
                }
            }
        }
    }

    private void Pump(object subsystem, ChannelRead read)
    {
        var sinceOpen = Stopwatch.StartNew();
        while (sinceOpen.Elapsed < Longest && !read.IsSettled(sinceOpen.Elapsed))
        {
            try
            {
                _types.SendRequests.Invoke(subsystem, null);
                _types.ProcessReplies.Invoke(subsystem, null);
            }
            catch (Exception)
            {
                // A failed pump leaves the read to time out or return what arrived.
            }

            Thread.Sleep(10);
        }
    }

    private void PumpFor(TimeSpan duration)
    {
        var subsystem = _types.GetSubsystem();
        if (subsystem is null)
        {
            return;
        }

        var until = Stopwatch.StartNew();
        while (until.Elapsed < duration)
        {
            try
            {
                _types.ProcessReplies.Invoke(subsystem, null);
            }
            catch (Exception)
            {
                // Best effort while FM processes the event.
            }

            Thread.Sleep(10);
        }
    }

    private static void TryInvoke(MethodInfo method, object target, object argument)
    {
        try
        {
            method.Invoke(target, new[] { argument });
        }
        catch (Exception)
        {
            // Best effort cleanup.
        }
    }

    private void CaptureData(object keys, object values)
    {
        var read = Volatile.Read(ref _activeRead);
        if (read is null)
        {
            return;
        }

        var keyCount = (int)_types.SpanLength.Invoke(keys, null)!;
        var keyData = SpanData(keys, keyCount);
        if (keyData == IntPtr.Zero)
        {
            return;
        }

        var valueCount = (int)_types.ListCount.Invoke(values, null)!;
        var count = Math.Min(valueCount, keyCount);
        for (var index = 0; index < count; index++)
        {
            var rawKey = ReadKey(keyData, index);
            if (!read.TryGetMember(rawKey, out var member))
            {
                continue;
            }

            var value = _types.ListItem.Invoke(values, new object[] { index });
            read.Receive(rawKey, _converter.ToInteropValue(value, member));
        }
    }

    private unsafe IntPtr SpanData(object span, int expectedLength)
    {
        if (expectedLength <= 0 || _types.PointerProperty.GetValue(span) is not IntPtr boxed || boxed == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        var body = (byte*)boxed + 16;
        var pointer = *(IntPtr*)body;
        var length = *(int*)(body + 8);
        var address = (ulong)pointer;
        return length == expectedLength && address > 0x10000 && address < 0x7FFF_FFFF_FFFFUL
            ? pointer
            : IntPtr.Zero;
    }

    private static unsafe ulong ReadKey(IntPtr data, int index) => *((ulong*)data + index);

    private sealed class ChannelRead
    {
        private readonly IReadOnlyDictionary<ulong, (int Index, string Member)> _expected;
        private readonly Dictionary<ulong, InteropValue> _values = new();
        private readonly HashSet<ulong> _answered = new();
        private readonly object _gate = new();
        private readonly Stopwatch _sinceUpdate = new();

        public ChannelRead(IReadOnlyDictionary<ulong, (int Index, string Member)> expected)
        {
            _expected = expected;
        }

        public void Start()
        {
            lock (_gate)
            {
                _sinceUpdate.Restart();
            }
        }

        public bool TryGetMember(ulong rawKey, out string member)
        {
            if (_expected.TryGetValue(rawKey, out var target))
            {
                member = target.Member;
                return true;
            }

            member = string.Empty;
            return false;
        }

        public void Receive(ulong rawKey, InteropValue value)
        {
            lock (_gate)
            {
                _answered.Add(rawKey);
                _values[rawKey] = value;
                _sinceUpdate.Restart();
            }
        }

        public bool IsSettled(TimeSpan sinceOpen)
        {
            lock (_gate)
            {
                if (sinceOpen >= Longest)
                {
                    return true;
                }

                if (_answered.Count >= _expected.Count)
                {
                    return true;
                }

                var quiet = _sinceUpdate.Elapsed >= Quiet;
                return _answered.Count > 0 && quiet && sinceOpen >= TimeSpan.FromMilliseconds(200)
                    || sinceOpen >= Patience && quiet;
            }
        }

        public IReadOnlyDictionary<ulong, InteropValue> Snapshot()
        {
            lock (_gate)
            {
                return new Dictionary<ulong, InteropValue>(_values);
            }
        }
    }
}
