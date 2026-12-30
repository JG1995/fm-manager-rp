using System;
using System.Collections.Generic;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Adapter.Selection;

public sealed record PersonCatalog(IReadOnlyList<PersonCandidate> Candidates);

public sealed class PersonCatalogReader
{
    private readonly PersonSearchReader _searchReader;
    private readonly PersonProfileReader _profileReader;

    public PersonCatalogReader(ISelectionInterop interop, SelectionContract contract)
    {
        if (interop is null)
        {
            throw new ArgumentNullException(nameof(interop));
        }

        if (contract is null)
        {
            throw new ArgumentNullException(nameof(contract));
        }

        _searchReader = new PersonSearchReader(interop, contract);
        _profileReader = new PersonProfileReader(interop, contract);
    }

    public SelectionReadResult<PersonCatalog> Read()
    {
        var search = _searchReader.Read();
        if (!search.Succeeded)
        {
            return SelectionResults.Failure<PersonCatalog>(
                search.Error ?? "The live person source is unavailable.");
        }

        var candidates = new List<PersonCandidate>(search.Value!.Uids.Count);
        foreach (var uid in search.Value.Uids)
        {
            var profile = _profileReader.Read(uid);
            candidates.Add(profile.Succeeded
                ? PersonCandidate.Readable(profile.Value!)
                : PersonCandidate.Unreadable(uid, profile.Error ?? $"Person {uid} is unreadable."));
        }

        return SelectionResults.Success(new PersonCatalog(candidates));
    }
}
