using System;
using System.Collections.Generic;
using System.Threading;

namespace FmManagerRp.Core.Selection;

/// <summary>
/// The live person search. FM matches the text itself and answers a page of people; the core
/// decides which of them are eligible. A call may wait for FM, so it is made off FM's main thread.
/// </summary>
public interface IPersonSearchPort
{
    /// <param name="cancellation">
    /// Cancelled when nobody waits for this search any more, for example because a newer text
    /// replaced it. The search then ends as soon as it can without leaving FM in the middle of an
    /// answer, and answers with a failed read.
    /// </param>
    PersonSearchRead Search(string query, CancellationToken cancellation);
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
