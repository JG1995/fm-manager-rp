using System;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Selection;

public sealed record PersonPreview(
    int Uid,
    PersonRecord Person,
    string DisplayName,
    string RoleContext,
    bool PlayingHistoryIsEmpty,
    bool NonPlayingHistoryIsEmpty)
{
    public PersonIdentity Identity => Person.Identity;

    public PersonHistory History => Person.History!;

    public static PersonPreview FromSearchResult(PersonSearchResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var history = result.Person.History!;
        return new PersonPreview(
            result.Uid,
            result.Person,
            result.DisplayName,
            result.RoleContext,
            history.Playing.Count == 0,
            history.NonPlaying.Count == 0);
    }
}
