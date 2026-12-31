using System;

namespace FmManagerRp.Adapter.Interop;

/// <summary>One property of one game object to read.</summary>
/// <param name="KeepNative">
/// Also keep a copy of FM's own value, so it can be handed back to FM unchanged, for a value whose
/// type the adapter does not take apart (a date, for example).
/// </param>
public sealed record ChannelRequest(FmReference Target, string Property, bool KeepNative = false);

public enum ChannelAnswerStatus
{
    /// <summary>The game answered with a value.</summary>
    Value = 1,

    /// <summary>The game answered, and only ever with null: the property is empty for this object.</summary>
    Null = 2,

    /// <summary>The game never answered. The value is unknown, not empty.</summary>
    Unanswered = 3,

    /// <summary>This game build has no such property on the object.</summary>
    UnknownProperty = 4,

    /// <summary>The read could not be made or was cancelled.</summary>
    Failed = 5,
}

/// <param name="Native">FM's own copy of the value, when the request asked to keep one. Only the live gateway reads it.</param>
public sealed record ChannelAnswer(ChannelAnswerStatus Status, InteropValue? Value, string? Error, object? Native = null)
{
    public static ChannelAnswer Of(InteropValue value, object? native = null) =>
        new(ChannelAnswerStatus.Value, value, null, native);

    public static ChannelAnswer Null { get; } = new(ChannelAnswerStatus.Null, InteropValue.Null, null);

    public static ChannelAnswer Unanswered(string property) =>
        new(ChannelAnswerStatus.Unanswered, null, $"FM did not answer the read of '{property}'.");

    public static ChannelAnswer UnknownProperty(string property, string referenceType) =>
        new(ChannelAnswerStatus.UnknownProperty, null, $"'{property}' is not a property of {referenceType} in this game build.");

    public static ChannelAnswer Failed(string error) => new(ChannelAnswerStatus.Failed, null, error);
}

/// <summary>
/// How long a channel is watched before its answer is taken. FM answers a channel more than once
/// and its first answer can be null, so a value is taken only after the channel has gone quiet.
/// </summary>
/// <param name="Quiet">Silence after a value before it is taken as the answer.</param>
/// <param name="NullQuiet">Silence after a null-only answer before the property counts as empty.</param>
/// <param name="Patience">How long an unanswered channel is kept open.</param>
/// <param name="Longest">The cap for a channel that keeps changing.</param>
/// <param name="OpensPerTick">The most channels opened in one game tick.</param>
public sealed record ChannelTiming(
    TimeSpan Quiet,
    TimeSpan NullQuiet,
    TimeSpan Patience,
    TimeSpan Longest,
    int OpensPerTick)
{
    // Quiet, patience and cap follow the reads ValueScout proved against FM27 27.2 (600 ms, 2 s,
    // 6 s). A value needs less silence than a null because a later null never replaces it.
    public static ChannelTiming Default { get; } = new(
        Quiet: TimeSpan.FromMilliseconds(250),
        NullQuiet: TimeSpan.FromMilliseconds(600),
        Patience: TimeSpan.FromSeconds(2),
        Longest: TimeSpan.FromSeconds(6),
        OpensPerTick: 256);
}

/// <summary>One thing FM said on a watched channel: a value, or why the channel could not be opened.</summary>
public sealed record ChannelUpdate(int Index, ChannelAnswer Answer);

/// <summary>
/// The things a channel read asks of the running game. The live implementation binds them to
/// FM's interop subsystem; every call is made on the game's main thread.
/// </summary>
internal interface IChannelGateway
{
    /// <summary>Finds a property of a game object by the name FM gives it at run time.</summary>
    bool TryResolveProperty(FmReference target, string propertyName, out uint propertyId);

    /// <summary>Registers a node under <paramref name="key"/> and opens a channel on it.</summary>
    void OpenChannel(ulong key, FmReference target, uint propertyId);

    /// <summary>Closes the channel and removes its node.</summary>
    void CloseChannel(ulong key);

    /// <summary>Writes a value through an open channel, as a bound control of FM's UI does.</summary>
    void WriteChannel(ulong key, InteropValue value);
}
