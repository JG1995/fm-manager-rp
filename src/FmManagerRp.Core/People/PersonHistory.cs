using System;
using System.Collections.Generic;

namespace FmManagerRp.Core.People;

public sealed record PlayingHistoryEntry(
    int Year,
    string Club,
    string Division,
    int Appearances,
    int Goals);

public sealed record NonPlayingHistoryEntry(
    int Year,
    string Role,
    string Club);

public sealed record PersonHistory(
    IReadOnlyList<PlayingHistoryEntry> Playing,
    IReadOnlyList<NonPlayingHistoryEntry> NonPlaying)
{
    public static PersonHistory Empty { get; } = new(
        Array.Empty<PlayingHistoryEntry>(),
        Array.Empty<NonPlayingHistoryEntry>());
}
