using System;
using System.Reflection;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.UI;

namespace FmManagerRp.Adapter.Fm;

/// <summary>FM's controls of the Name step, found by the names FM gives them and called by reflection.</summary>
internal sealed class ManagerCreationScreen : IManagerCreationScreen
{
    private readonly IFmUi _ui;
    private readonly FmUiTypes _types;

    public ManagerCreationScreen(IFmUi ui, FmUiTypes types)
    {
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _types = types ?? throw new ArgumentNullException(nameof(types));
    }

    public bool IsNameStepOpen()
    {
        try
        {
            return _ui.FindNameStepDocument() is not null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public ManagerNamesRead ReadNames()
    {
        try
        {
            return ManagerNamesRead.Of(
                TextOf(NameBoxIn(SelectionContract.ManagerCreation.FirstNameTemplate, "first-name"), "first-name"),
                TextOf(NameBoxIn(SelectionContract.ManagerCreation.LastNameTemplate, "second-name"), "second-name"));
        }
        catch (Exception exception)
        {
            return ManagerNamesRead.Failed(GameFailure.Reason(exception));
        }
    }

    public string? SetNames(string firstName, string secondName) => Attempt(() =>
    {
        // SetValue writes the bound persona field, shows the text and queues the box's text-changed events.
        _types.TextBoxSetValue.Invoke(
            NameBoxIn(SelectionContract.ManagerCreation.FirstNameTemplate, "first-name"),
            new object[] { firstName });
        _types.TextBoxSetValue.Invoke(
            NameBoxIn(SelectionContract.ManagerCreation.LastNameTemplate, "second-name"),
            new object[] { secondName });
    });

    public string? SetGender(bool female) => Attempt(() =>
    {
        var group = Required(
            FirstDescendant(Named(Root(), SelectionContract.ManagerCreation.Pronouns, "pronouns area"), _types.AsRadioGroup),
            "The pronouns control of manager creation was not found.");

        // SelectValue(index, notify, isInitialSelection, forceBinding): notifying is what counts the field as filled.
        var option = female
            ? SelectionContract.ManagerCreation.SheHerIndex
            : SelectionContract.ManagerCreation.HeHimIndex;
        _types.RadioGroupSelect.Invoke(group, new object[] { option, true, false, false });
    });

    public string? SetDateOfBirth(object nativeGameDate) => Attempt(() =>
    {
        if (!_types.TypedValue.IsInstanceOfType(nativeGameDate))
        {
            throw new InvalidOperationException("The date of birth is not a value of FM's own.");
        }

        var calendar = Named(Root(), SelectionContract.ManagerCreation.Calendar, "calendar");
        var widget = Required(
            _types.AsDateSelector.Invoke(Named(calendar, SelectionContract.ManagerCreation.DateSelector, "date control"), null),
            "The date control of manager creation is not FM's date selector.");
        var bindings = Required(
            _types.DateSelectorBindings.Invoke(widget, null),
            "The date control of manager creation is not bound yet.");
        var key = _types.DateSelectorKey.Invoke(widget, null);

        // The widget's own binding: the value reaches the persona and the widget shows it.
        _types.BindingsSet.Invoke(bindings, new[] { key, nativeGameDate, _types.UpdateHandler });
    });

    private object Root() => Required(_ui.FindNameStepDocument(), "The name step of manager creation is not open.");

    private object Named(object within, string name, string what) =>
        Required(_ui.Find(within, name), $"The {what} of manager creation was not found.");

    private object NameBoxIn(string template, string what) =>
        Required(
            _types.AsTextBox.Invoke(
                Named(Named(Root(), template, what + " field"), SelectionContract.ManagerCreation.NameBox, what + " box"),
                null),
            $"The {what} box of manager creation is not FM's text box.");

    private string TextOf(object nameBox, string what)
    {
        var field = Required(
            _types.TextBoxField.Invoke(nameBox, null),
            $"The {what} box of manager creation holds no text field.");
        return _types.TextFieldValue.Invoke(field, null) as string ?? string.Empty;
    }

    /// <summary>The first element below <paramref name="element"/> that is of the FM type <paramref name="cast"/> casts to.</summary>
    private object? FirstDescendant(object element, MethodInfo cast)
    {
        foreach (var child in _ui.Children(element))
        {
            if ((cast.Invoke(child, null) ?? FirstDescendant(child, cast)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static T Required<T>(T? value, string whyMissing)
        where T : class =>
        value ?? throw new InvalidOperationException(whyMissing);

    private static string? Attempt(Action change)
    {
        try
        {
            change();
            return null;
        }
        catch (Exception exception)
        {
            return GameFailure.Reason(exception);
        }
    }
}
