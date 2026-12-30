using System;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Adapter.Selection;

public sealed record ConfirmationValidation(bool Succeeded, PersonRecord? Person, string? Error)
{
    public static ConfirmationValidation Ok(PersonRecord person) => new(true, person, null);

    public static ConfirmationValidation Rejected(string error) => new(false, null, error);
}

public sealed class ExistingPersonSelectorController
{
    private readonly PersonSelectorSession _session;
    private readonly IExistingPersonSelectorView _view;
    private readonly Func<PersonPreview, ConfirmationValidation> _confirmValidator;
    private bool _closed;

    internal ExistingPersonSelectorController(
        PersonSelectorSession session,
        IExistingPersonSelectorView view,
        Func<PersonPreview, ConfirmationValidation> confirmValidator)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _view = view ?? throw new ArgumentNullException(nameof(view));
        _confirmValidator = confirmValidator ?? throw new ArgumentNullException(nameof(confirmValidator));
    }

    public SelectorSnapshot Snapshot => _session.Snapshot;

    public bool IsClosed => _closed;

    public void SetSearchText(string? text)
    {
        if (_closed)
        {
            return;
        }

        _session.SetSearchText(text);
        Publish();
    }

    public void HandleKey(SelectorInputKey key, bool shift = false)
    {
        if (_closed)
        {
            return;
        }

        switch (key)
        {
            case SelectorInputKey.Tab:
                Execute(shift ? SelectorCommand.FocusPrevious : SelectorCommand.FocusNext);
                break;
            case SelectorInputKey.Enter:
            case SelectorInputKey.Space:
                Execute(SelectorCommand.Activate);
                break;
            case SelectorInputKey.Escape:
                Execute(SelectorCommand.Cancel);
                break;
            case SelectorInputKey.UpArrow:
                Execute(SelectorCommand.SelectPreviousResult);
                break;
            case SelectorInputKey.DownArrow:
                Execute(SelectorCommand.SelectNextResult);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(key), key, "Unsupported selector key.");
        }
    }

    public void Execute(SelectorCommand command)
    {
        if (_closed)
        {
            return;
        }

        if (command == SelectorCommand.Activate && IsConfirmingPreview())
        {
            ConfirmPreview();
            return;
        }

        _session.Execute(command);
        Publish();
    }

    internal void PublishInitial() => Publish();

    private bool IsConfirmingPreview() =>
        Snapshot.Mode == SelectorMode.Preview
        && Snapshot.Focus == SelectorFocus.PreviewConfirm
        && Snapshot.Preview is not null;

    private void ConfirmPreview()
    {
        var preview = Snapshot.Preview!;
        var validation = _confirmValidator(preview);
        if (!validation.Succeeded || validation.Person is null)
        {
            _session.RejectConfirmation(validation.Error ?? "The selected person could not be confirmed.");
            Publish();
            return;
        }

        _session.ConfirmSelection(validation.Person);
        Publish();
    }

    private void Publish()
    {
        if (_closed)
        {
            return;
        }

        var outcome = _session.Outcome;
        if (outcome is not null && outcome.Closed)
        {
            _closed = true;
            _view.Close(outcome.Confirmed && outcome.SelectedPerson is not null
                ? ExistingPersonSelectionResult.ConfirmedSelection(outcome.SelectedPerson)
                : ExistingPersonSelectionResult.Cancelled());
            return;
        }

        _view.Render(Snapshot);
    }
}
