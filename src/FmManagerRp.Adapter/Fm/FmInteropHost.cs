using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using BepInEx.Logging;
using FmManagerRp.Adapter.Interop;
using HarmonyLib;

namespace FmManagerRp.Adapter.Fm;

/// <summary>
/// The one place the game is hooked. FM's interop subsystem ticks on the game's main thread; the
/// host runs the plugin's main-thread work from that tick, hands FM's channel values to the
/// channel reader, and reports the events FM's own UI sends. Nothing may escape from a hook into
/// the game: an exception thrown into IL2CPP code can take the process down.
/// </summary>
internal sealed class FmInteropHost : IDisposable
{
    private static FmInteropHost? s_active;

    private readonly Harmony _harmony;
    private readonly ManualLogSource _log;
    private readonly FmInteropTypes _types;
    private readonly FmValueConverter _converter;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private int _reportedFailures;
    private int _gameThreadId;
    private bool _disposed;

    private FmInteropHost(Harmony harmony, ManualLogSource log, FmInteropTypes types)
    {
        _harmony = harmony;
        _log = log;
        _types = types;
        _converter = new FmValueConverter(types);
        Gateway = new FmGateway(types, _converter);
        Reader = new ChannelReader(Gateway, () => _clock.Elapsed);
    }

    public FmGateway Gateway { get; }

    public ChannelReader Reader { get; }

    public FmInteropTypes Types => _types;

    public FmValueConverter Converter => _converter;

    /// <summary>Raised on the game's main thread once a tick, after FM has processed its replies.</summary>
    public event Action? Ticked;

    /// <summary>Raised on the game's main thread with the number of every event FM's UI sends to the simulation.</summary>
    public event Action<uint>? EventSeen;

    /// <summary>
    /// As <see cref="EventSeen"/>, with the event's target and data copied. Copying costs something
    /// for every event, so only the interop trace subscribes.
    /// </summary>
    public event Action<FmEvent>? EventTraced;

    /// <summary>Resolves FM's interop members and hooks them. Null, with the reason logged, when a member is missing.</summary>
    public static FmInteropHost? TryInstall(ManualLogSource log)
    {
        ArgumentNullException.ThrowIfNull(log);
        FmInteropHost host;
        try
        {
            host = new FmInteropHost(new Harmony(Plugin.PluginGuid + ".interop"), log, FmInteropTypes.Resolve());
            host.Patch(host._types.ProcessReplies, postfix: nameof(Hooks.AfterProcessReplies));
            host.Patch(host._types.ChannelDataChanged, prefix: nameof(Hooks.BeforeChannelDataChanged));
            host.Patch(host._types.SendEvent, prefix: nameof(Hooks.BeforeSendEvent));
        }
        catch (Exception exception)
        {
            log.LogWarning($"FM's live interop is unavailable in this game build: {GameFailure.Reason(exception)}");
            return null;
        }

        Volatile.Write(ref s_active, host);
        return host;
    }

    /// <summary>
    /// Unhooks the game and fails every pending read, without waiting. The channels the plugin
    /// holds open are closed in FM only on the thread FM ticks on; from any other thread FM cannot
    /// be called, and it keeps them until the game ends.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Interlocked.CompareExchange(ref s_active, null, this);
        _harmony.UnpatchSelf();
        try
        {
            Reader.Abandon(releaseChannels: Environment.CurrentManagedThreadId == Volatile.Read(ref _gameThreadId));
        }
        catch (Exception)
        {
            // The game may already be shutting its interop layer down.
        }
    }

    private void Patch(MethodInfo target, string? prefix = null, string? postfix = null)
    {
        HarmonyMethod? Hook(string? name) =>
            name is null ? null : new HarmonyMethod(typeof(Hooks).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic));
        _harmony.Patch(target, prefix: Hook(prefix), postfix: Hook(postfix));
    }

    private void Tick(object subsystem)
    {
        Volatile.Write(ref _gameThreadId, Environment.CurrentManagedThreadId);
        Gateway.Subsystem = subsystem;
        Guarded("tick", () => Ticked?.Invoke());
        Guarded("channel reader", Reader.Tick);
    }

    private void Deliver(object keys, object values)
    {
        var keyCount = (int)_types.SpanLength.Invoke(keys, null)!;
        var keyData = SpanData(keys, keyCount);
        if (keyData == IntPtr.Zero)
        {
            return;
        }

        var count = Math.Min((int)_types.TypedValueListCount.Invoke(values, null)!, keyCount);
        for (var index = 0; index < count; index++)
        {
            var key = ReadKey(keyData, index);
            if (Reader.Expects(key, out var keepNative))
            {
                // FM reuses the value once its handler returns, so it is copied here.
                var value = _types.TypedValueListItem.Invoke(values, new object[] { index });
                var native = keepNative && value is not null ? _types.TypedCopy.Invoke(null, new[] { value }) : null;
                Reader.Deliver(key, _converter.Convert(value), native);
            }
        }
    }

    private void Report(uint id, object? target, object? data)
    {
        EventSeen?.Invoke(id);
        var traced = EventTraced;
        if (traced is not null)
        {
            traced(new FmEvent(id, target is null ? null : _converter.DescribeReference(target), _converter.Convert(data)));
        }
    }

    // Il2CppInterop's span indexer returns one constant address, so the boxed span's own fields
    // are read: after the 16-byte object header, the element pointer and the int length. The
    // pointer is trusted only when that length is the one the span reports. (Ported from ValueScout.)
    private unsafe IntPtr SpanData(object span, int expectedLength)
    {
        if (expectedLength <= 0 || _types.ObjectPointer.GetValue(span) is not IntPtr boxed || boxed == IntPtr.Zero)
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

    private void Guarded(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            // A hook that keeps failing would otherwise write a line every frame.
            if (Interlocked.Increment(ref _reportedFailures) <= 5)
            {
                _log.LogWarning($"FM Manager RP's {what} failed: {GameFailure.Reason(exception)}");
            }
        }
    }

    /// <summary>
    /// The Harmony hooks. Harmony binds their arguments by the game method's parameter names, which
    /// the installed-game test checks.
    /// </summary>
    private static class Hooks
    {
        internal static void AfterProcessReplies(object __instance)
        {
            var host = Volatile.Read(ref s_active);
            if (host is not null && __instance is not null)
            {
                host.Tick(__instance);
            }
        }

        internal static void BeforeChannelDataChanged(object keys, object values)
        {
            var host = Volatile.Read(ref s_active);
            if (host is not null && keys is not null && values is not null)
            {
                host.Guarded("channel data hook", () => host.Deliver(keys, values));
            }
        }

        internal static void BeforeSendEvent(uint eventID, object objectTo, object data)
        {
            var host = Volatile.Read(ref s_active);
            if (host is not null)
            {
                host.Guarded("event hook", () => host.Report(eventID, objectTo, data));
            }
        }
    }
}

/// <summary>An event FM's UI sent to the simulation: its number, the object it was sent to, and its data.</summary>
internal sealed record FmEvent(uint Id, FmReference? Target, InteropValue Data);
