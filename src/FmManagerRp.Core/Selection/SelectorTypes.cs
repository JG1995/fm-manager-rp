using System.Collections.Generic;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Selection;

public enum SelectorMode
{
    /// <summary>The search text is blank or too short to search: a hint, no results, not an error.</summary>
    Browse = 0,
    Searching = 1,
    Results = 2,
    NoResults = 3,

    /// <summary>The search could not be read. This is an error, never an empty result.</summary>
    SearchFailed = 4,
    LoadingPreview = 5,
    Preview = 6,
    Confirming = 7,

    /// <summary>The selector cannot be used at all; only cancelling is possible.</summary>
    Unavailable = 8,
}

public enum SelectorFocus
{
    SearchInput = 0,
    ResultsList = 1,
    PreviewConfirm = 2,
    PreviewBack = 3,
    CancelAction = 4,
}

public enum SelectorCommand
{
    FocusNext = 0,
    FocusPrevious = 1,
    SelectNextResult = 2,
    SelectPreviousResult = 3,
    Activate = 4,
    Back = 5,
    Cancel = 6,
    Confirm = 7,
}

/// <summary>
/// A read the session needs before it can continue. The session reads nothing itself: whoever drives it
/// takes the request, performs the read and reports the answer under the same <see cref="Id"/>.
/// </summary>
public abstract record SelectorRequest(int Id);

public sealed record SearchRequest(int Id, string Query) : SelectorRequest(Id);

public sealed record PreviewRequest(int Id, PersonSummary Person) : SelectorRequest(Id);

public sealed record ConfirmRequest(int Id, PersonRecord Previewed) : SelectorRequest(Id);

public sealed record SelectorOutcome(bool Closed, bool Confirmed, PersonRecord? SelectedPerson)
{
    public static SelectorOutcome CreateCancelled() => new(true, false, null);

    public static SelectorOutcome CreateConfirmed(PersonRecord person) => new(true, true, person);
}

public sealed record SelectorSnapshot(
    SelectorMode Mode,
    string SearchText,
    IReadOnlyList<PersonSearchResult> Results,
    int FocusedResultIndex,
    SelectorFocus Focus,
    PersonPreview? Preview,
    string? Message,
    string? Error,
    IReadOnlyList<ExcludedPerson> Excluded,
    bool IsBusy,
    bool Truncated)
{
    public bool HasResults => Results.Count > 0;
}
