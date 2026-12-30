using System;
using System.Collections.Generic;

namespace FmManagerRp.Core.People;

public sealed class LivePersonResolver
{
    private readonly IPersonSource _liveSource;
    private readonly IReadOnlyList<IPersonSupplement> _supplements;

    public LivePersonResolver(IPersonSource liveSource, params IPersonSupplement[] supplements)
    {
        _liveSource = liveSource ?? throw new ArgumentNullException(nameof(liveSource));
        _supplements = supplements ?? Array.Empty<IPersonSupplement>();
    }

    public PersonResolution Resolve(int uid)
    {
        if (uid <= 0)
        {
            return PersonResolution.Rejected("The selected person UID is invalid.");
        }

        if (!_liveSource.TryRead(uid, out var live) || live is null)
        {
            return PersonResolution.Rejected($"Person {uid} is not available in the live new-career source.");
        }

        var identity = live.Identity;
        foreach (var supplement in _supplements)
        {
            if (!supplement.TryRead(uid, out var extra) || extra is null || extra.Identity.Uid != uid)
            {
                continue;
            }

            identity = MergeMissing(identity, extra.Identity);
        }

        return PersonResolution.Resolved(live with { Identity = identity });
    }

    private static PersonIdentity MergeMissing(PersonIdentity live, PersonIdentity supplement) =>
        live with
        {
            FirstName = string.IsNullOrWhiteSpace(live.FirstName) ? supplement.FirstName : live.FirstName,
            SecondName = string.IsNullOrWhiteSpace(live.SecondName) ? supplement.SecondName : live.SecondName,
            CommonName = string.IsNullOrWhiteSpace(live.CommonName) ? supplement.CommonName : live.CommonName,
        };
}

public sealed record PersonResolution(bool IsResolved, PersonRecord? Person, string? Error)
{
    public static PersonResolution Resolved(PersonRecord person) => new(true, person, null);

    public static PersonResolution Rejected(string error) => new(false, null, error);
}
