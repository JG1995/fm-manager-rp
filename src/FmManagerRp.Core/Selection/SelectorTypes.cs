using System.Collections.Generic;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Selection;

public enum SelectorMode
{
    Browse = 0,
    Results = 1,
    NoResults = 2,
    Preview = 3,
    Unavailable = 4,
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
    IReadOnlyList<ExcludedPerson> Excluded)
{
    public bool HasResults => Results.Count > 0;
}
