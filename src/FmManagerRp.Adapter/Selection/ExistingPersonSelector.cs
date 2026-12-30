using System;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Adapter.Selection;

/// <summary>
/// Manager-creation entry action and adapter binding for the native existing-person selector.
/// The selector returns a confirmed selection for manager-creation fields; it does not apply it.
/// </summary>
public sealed class ExistingPersonSelector
{
    public const string EntryActionLabel = "Use Existing Person";

    private readonly IMainThreadDispatcher _dispatcher;
    private readonly PersonCatalogReader _catalogReader;
    private readonly PersonProfileReader _profileReader;

    public ExistingPersonSelector(
        ISelectionInterop interop,
        SelectionContract contract,
        IMainThreadDispatcher dispatcher)
    {
        if (interop is null)
        {
            throw new ArgumentNullException(nameof(interop));
        }

        if (contract is null)
        {
            throw new ArgumentNullException(nameof(contract));
        }

        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _catalogReader = new PersonCatalogReader(interop, contract);
        _profileReader = new PersonProfileReader(interop, contract);
    }

    public string ActionLabel => EntryActionLabel;

    public ExistingPersonSelectorController Open(IExistingPersonSelectorView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        var catalog = _dispatcher.Invoke(_catalogReader.Read);
        var session = catalog.Succeeded
            ? new PersonSelectorSession(catalog.Value!.Candidates)
            : new PersonSelectorSession(
                Array.Empty<PersonCandidate>(),
                catalog.Error ?? "The live person source is unavailable.");
        var controller = new ExistingPersonSelectorController(session, view, _dispatcher, ValidateConfirmation);
        controller.PublishInitial();
        return controller;
    }

    private ConfirmationValidation ValidateConfirmation(PersonPreview preview)
    {
        var read = _dispatcher.Invoke(() => _profileReader.Read(preview.Uid));
        if (!read.Succeeded || read.Value is null)
        {
            return ConfirmationValidation.Rejected(
                $"The selected person no longer resolves in the live new-career source: {read.Error}");
        }

        var eligibility = PersonEligibility.Evaluate(read.Value);
        if (!eligibility.IsEligible)
        {
            return ConfirmationValidation.Rejected(
                eligibility.Reason ?? "The selected person is not eligible.");
        }

        if (!SameIdentityAndHistory(preview.Person, read.Value))
        {
            return ConfirmationValidation.Rejected(
                "The selected person changed in the live new-career source. Review the selection again.");
        }

        return ConfirmationValidation.Ok(read.Value);
    }

    private static bool SameIdentityAndHistory(PersonRecord expected, PersonRecord actual) =>
        expected.Identity == actual.Identity
        && PersonRecordComparer.AreEquivalent(
            expected with { Traits = null },
            actual with { Traits = null });
}
