using FmManagerRp.Core.People;

namespace FmManagerRp.Adapter.Selection;

public sealed record ExistingPersonSelectionResult(bool Confirmed, PersonRecord? SelectedPerson)
{
    public static ExistingPersonSelectionResult Cancelled() => new(false, null);

    public static ExistingPersonSelectionResult ConfirmedSelection(PersonRecord person) => new(true, person);
}
