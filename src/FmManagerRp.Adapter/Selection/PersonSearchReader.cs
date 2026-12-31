using System;
using System.Collections.Generic;
using FmManagerRp.Adapter.Interop;

namespace FmManagerRp.Adapter.Selection;

public sealed record PersonSearchResults(IReadOnlyList<int> Uids, int ReportedCount);

public sealed class PersonSearchReader
{
    private readonly ISelectionInterop _interop;
    private readonly SelectionContract _contract;

    public PersonSearchReader(ISelectionInterop interop, SelectionContract contract)
    {
        _interop = interop ?? throw new ArgumentNullException(nameof(interop));
        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
    }

    public SelectionReadResult<PersonSearchResults> Read()
    {
        if (_contract.Version != SelectionContractCatalog.CurrentVersion)
        {
            return SelectionResults.Failure<PersonSearchResults>(
                $"Unsupported selection contract version {_contract.Version}.");
        }

        var resultsRead = _interop.ReadSearchMember(_contract.Layout.SearchResultsMember);
        if (!resultsRead.Succeeded || resultsRead.Value is null)
        {
            return SelectionResults.Failure<PersonSearchResults>(
                resultsRead.Error ?? "The live person search results are unavailable.");
        }

        if (resultsRead.Value is InteropInvalidValue invalidResults)
        {
            return SelectionResults.Failure<PersonSearchResults>(invalidResults.Error);
        }

        if (resultsRead.Value is not InteropListValue list)
        {
            return SelectionResults.Failure<PersonSearchResults>(
                $"Search member '{_contract.Layout.SearchResultsMember}' is not a list.");
        }

        var countRead = _interop.ReadSearchMember(_contract.Layout.SearchCountMember);
        if (countRead.Succeeded && countRead.Value is InteropInvalidValue invalidCount)
        {
            return SelectionResults.Failure<PersonSearchResults>(invalidCount.Error);
        }

        if (!countRead.Succeeded
            || countRead.Value is not InteropIntegerValue countValue
            || countValue.Value < 0
            || countValue.Value > int.MaxValue
            || countValue.Value < list.Items.Count)
        {
            return SelectionResults.Failure<PersonSearchResults>(
                $"Search member '{_contract.Layout.SearchCountMember}' is unavailable or invalid.");
        }

        var seen = new HashSet<int>();
        var uids = new List<int>(list.Items.Count);
        foreach (var item in list.Items)
        {
            if (item is InteropInvalidValue invalidItem)
            {
                return SelectionResults.Failure<PersonSearchResults>(invalidItem.Error);
            }

            if (item is not InteropReferenceValue reference)
            {
                return SelectionResults.Failure<PersonSearchResults>(
                    "The live person search contained an item that is not a record reference.");
            }

            if (reference.RecordKind != _contract.Layout.PersonRecordKind)
            {
                return SelectionResults.Failure<PersonSearchResults>(
                    $"The live person search contained record kind {reference.RecordKind}, not person.");
            }

            if (reference.Index <= 0)
            {
                return SelectionResults.Failure<PersonSearchResults>(
                    "The live person search contained a non-positive person UID.");
            }

            if (seen.Add(reference.Index))
            {
                uids.Add(reference.Index);
            }
        }

        return SelectionResults.Success(
            new PersonSearchResults(uids, (int)countValue.Value));
    }
}
