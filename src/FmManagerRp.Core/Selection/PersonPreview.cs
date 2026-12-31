using System;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Selection;

/// <summary>
/// The identity and history the user reviews before confirming. The flags tell a history that is
/// genuinely empty apart from one that has entries; a history that could not be read never reaches a preview.
/// </summary>
public sealed record PersonPreview(
    PersonRecord Person,
    string DisplayName,
    string RoleContext,
    bool PlayingHistoryIsEmpty,
    bool NonPlayingHistoryIsEmpty)
{
    public const string EmptyPlayingHistoryMessage = "No playing history is recorded for this person.";

    public const string EmptyNonPlayingHistoryMessage = "No non-playing history is recorded for this person.";

    public static PersonPreview FromRecord(PersonRecord person)
    {
        ArgumentNullException.ThrowIfNull(person);
        var history = person.History
            ?? throw new ArgumentException("A preview needs a person whose history was read.", nameof(person));
        return new PersonPreview(
            person,
            person.Identity.Name,
            PersonSearchQuery.DescribeRole(person.Details, person.Traits),
            history.Playing.Count == 0,
            history.NonPlaying.Count == 0);
    }
}
