using System;
using System.Collections.Generic;

namespace FmManagerRp.Adapter.Interop;

/// <summary>
/// What the features ask of the running game, in terms of FM's own objects and properties. The
/// live implementation marshals every call to the game's main thread; a read waits there across
/// game ticks, so the caller must not be the main thread itself.
/// </summary>
internal interface IGameInterop
{
    /// <summary>The running game's own reference, or that no game is open, or that it could not be read.</summary>
    GameRead ReadGame();

    /// <summary>Reads each property once. The answers keep the order of the requests.</summary>
    IReadOnlyList<ChannelAnswer> Read(IReadOnlyList<ChannelRequest> requests);

    /// <summary>
    /// Keeps a channel open for each request. <paramref name="onUpdate"/> is called on the game's
    /// main thread for every value FM sends.
    /// </summary>
    IGameWatch Watch(IReadOnlyList<ChannelRequest> requests, Action<ChannelUpdate> onUpdate);

    /// <summary>Sends one of FM's own events to a game object, as FM's UI does.</summary>
    InteropResult SendEvent(uint eventId, FmReference target);
}

/// <summary>Channels kept open until disposed.</summary>
internal interface IGameWatch : IDisposable
{
    /// <summary>Writes a value through the channel of the request at <paramref name="index"/>, as a bound control does.</summary>
    void Write(int index, InteropValue value);
}

/// <param name="IsOpen">False when FM answered that no game is open; true when a game is open or the answer is unknown.</param>
internal sealed record GameRead(FmReference? Game, string? Error, bool IsOpen = true)
{
    public bool Succeeded => Game is not null;

    public static GameRead Of(FmReference game) => new(game, null);

    /// <summary>FM has no game open. This is a fact about FM, not a failed read.</summary>
    public static GameRead NoGame() => new(null, "No game is open in FM.", IsOpen: false);

    /// <summary>The running game could not be read; whether one is open is unknown.</summary>
    public static GameRead Failed(string error) => new(null, error);
}

internal sealed record InteropResult(bool Succeeded, string? Error)
{
    public static InteropResult Ok { get; } = new(true, null);

    public static InteropResult Failed(string error) => new(false, error);
}
