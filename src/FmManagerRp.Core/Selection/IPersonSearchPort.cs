using System;
using System.Collections.Generic;

namespace FmManagerRp.Core.Selection;

/// <summary>
/// The live person search. FM matches the text itself and answers a page of people; the core
/// decides which of them are eligible. A call may wait for FM, so it is made off FM's main thread.
/// </summary>
public interface IPersonSearchPort
{
    PersonSearchRead Search(string query);
}

/// <summary>
/// What a search read: the candidates in FM's order, and whether FM had more than were taken. A
/// failed read is not an empty one.
/// </summary>
public sealed record PersonSearchRead(
    bool Succeeded,
    IReadOnlyList<PersonCandidate> Candidates,
    bool Truncated,
    string? Error)
{
    public static PersonSearchRead Found(IReadOnlyList<PersonCandidate> candidates, bool truncated) =>
        new(true, candidates ?? throw new ArgumentNullException(nameof(candidates)), truncated, null);

    public static PersonSearchRead Failed(string error) =>
        new(
            false,
            Array.Empty<PersonCandidate>(),
            false,
            string.IsNullOrWhiteSpace(error) ? "The live person search is unavailable." : error);
}
