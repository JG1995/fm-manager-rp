using System;

namespace FmManagerRp.Adapter.UI;

/// <summary>The controls the plugin adds to FM's screens, put together the way FM puts its own together.</summary>
internal static class FmControls
{
    /// <summary>Gives the element FM's USS classes and returns it.</summary>
    public static object Styled(this IFmUi ui, object element, params string[] classes)
    {
        foreach (var className in classes)
        {
            ui.AddClass(element, className);
        }

        return element;
    }

    /// <summary>A button as FM builds its own: the control, and its label as a child text.</summary>
    public static object CreateButton(this IFmUi ui, string label, string buttonClass, Action onClick) =>
        ui.CreateButton(label, buttonClass, onClick, FmClasses.ButtonLabel, FmClasses.PrimaryText);

    public static object CreateButton(
        this IFmUi ui,
        string label,
        string buttonClass,
        Action onClick,
        params string[] labelClasses)
    {
        var button = ui.Styled(ui.CreateButton(onClick), buttonClass);
        ui.Add(button, ui.Styled(ui.CreateText(label), labelClasses));
        return button;
    }
}
