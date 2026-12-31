using System;
using System.Reflection;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.UI;

namespace FmManagerRp.Adapter.Fm;

/// <summary>The text of the two name boxes of FM's manager creation, or why they could not be read.</summary>
internal sealed record ManagerNamesRead(bool Succeeded, string FirstName, string SecondName, string? Error)
{
    public static ManagerNamesRead Of(string firstName, string secondName) => new(true, firstName, secondName, null);

    public static ManagerNamesRead Failed(string error) => new(false, string.Empty, string.Empty, error);
}

/// <summary>
/// The Name step of FM's manager creation, filled the way the user fills it: through FM's own
/// controls, whose events keep the wizard's count of filled fields right. Main thread only. No
/// method throws; a setter answers null when FM took the value and otherwise says why not.
/// </summary>
internal interface IManagerCreationScreen
{
    bool IsNameStepOpen();

    ManagerNamesRead ReadNames();

    string? SetNames(string firstName, string secondName);

    string? SetGender(bool female);

    /// <param name="nativeGameDate">FM's own date value, as a read of a person's date of birth kept it.</param>
    string? SetDateOfBirth(object nativeGameDate);
}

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

    /// <summary>The root of the UI document that shows the Name step, or null while the step is not on screen.</summary>
    public static object? FindNameStepDocument(IFmUi ui)
    {
        ArgumentNullException.ThrowIfNull(ui);
        foreach (var root in ui.FindDocumentRoots())
        {
            if (ui.Find(root, SelectionContract.ManagerCreation.FirstNameTemplate) is not null)
            {
                return root;
            }
        }

        return null;
    }

    public bool IsNameStepOpen()
    {
        try
        {
            return FindNameStepDocument(_ui) is not null;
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

    private object Root() => Required(FindNameStepDocument(_ui), "The name step of manager creation is not open.");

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
