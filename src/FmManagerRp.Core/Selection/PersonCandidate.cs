using System;

namespace FmManagerRp.Core.Selection;

/// <summary>
/// One row FM returned for a search: either a readable summary or the reason it could not be read.
/// <see cref="Uid"/> is 0 when not even the unique id could be read.
/// </summary>
public sealed record PersonCandidate(int Uid, PersonSummary? Person, string? ReadError)
{
    public static PersonCandidate Readable(PersonSummary person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return new PersonCandidate(person.Identity?.Uid ?? 0, person, null);
    }

    public static PersonCandidate Unreadable(int uid, string error) =>
        new(uid, null, string.IsNullOrWhiteSpace(error) ? PersonEligibility.Unreadable : error);
}
