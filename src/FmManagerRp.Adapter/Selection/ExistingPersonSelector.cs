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

    private readonly ISelectionInterop _interop;
    private readonly IMainThreadDispatcher _dispatcher;
    private readonly SelectionCompatibility _compatibility;
    private readonly SelectionContract _contract;
    private readonly PersonCatalogReader _catalogReader;
    private readonly PersonProfileReader _profileReader;

    public ExistingPersonSelector(
        ISelectionInterop interop,
        SelectionContract contract,
        IMainThreadDispatcher dispatcher,
        SelectionCompatibility? compatibility = null)
    {
        if (interop is null)
        {
            throw new ArgumentNullException(nameof(interop));
        }

        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
        _interop = interop;
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _compatibility = compatibility ?? SelectionCompatibility.CurrentRuntime;
        _catalogReader = new PersonCatalogReader(interop, contract);
        _profileReader = new PersonProfileReader(interop, contract);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Performance",
        "CA1822:Mark members as static",
        Justification = "The selector binding exposes the label on the instance.")]
    public string ActionLabel => EntryActionLabel;

    public ExistingPersonSelectorController Open(IExistingPersonSelectorView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        var compatibilityError = _compatibility.Check(_contract);
        if (compatibilityError is null)
        {
            _dispatcher.Invoke(() =>
            {
                _interop.InvalidateLiveReads();
                return true;
            });
        }

        PersonSelectorSession session;
        if (compatibilityError is not null)
        {
            session = new PersonSelectorSession(Array.Empty<PersonCandidate>(), compatibilityError);
        }
        else
        {
            var catalog = _dispatcher.Invoke(_catalogReader.Read);
            session = catalog.Succeeded
                ? new PersonSelectorSession(catalog.Value!.Candidates)
                : new PersonSelectorSession(
                    Array.Empty<PersonCandidate>(),
                    catalog.Error ?? "The live person source is unavailable.");
        }

        var controller = new ExistingPersonSelectorController(session, view, _dispatcher, ValidateConfirmation);
        controller.PublishInitial();
        return controller;
    }

    private ConfirmationValidation ValidateConfirmation(PersonPreview preview)
    {
        var read = _dispatcher.Invoke(() =>
        {
            _interop.InvalidateLiveReads();
            return _profileReader.Read(preview.Uid);
        });
        var validation = LiveSelectionRevalidator.Revalidate(
            preview.Person,
            read.Succeeded ? read.Value : null,
            read.Error);
        return validation.Succeeded && validation.Person is not null
            ? ConfirmationValidation.Ok(validation.Person)
            : ConfirmationValidation.Rejected(validation.Error ?? "The selected person could not be confirmed.");
    }
}
