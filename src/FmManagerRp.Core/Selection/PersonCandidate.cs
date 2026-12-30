using System;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Selection;

public sealed record PersonCandidate(int Uid, PersonRecord? Person, string? ReadError)
{
    public static PersonCandidate Readable(PersonRecord person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return new PersonCandidate(person.Identity.Uid, person, null);
    }

    public static PersonCandidate Unreadable(int uid, string error) =>
        new(uid, null, string.IsNullOrWhiteSpace(error) ? "The person's data is unreadable." : error);
}
