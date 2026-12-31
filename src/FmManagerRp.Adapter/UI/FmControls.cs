using System;
using FmManagerRp.Adapter.Selection;

namespace FmManagerRp.Adapter.UI;

/// <summary>The controls the plugin adds to FM's screens, put together the way FM puts its own together.</summary>
internal static class FmControls
{
    /// <summary>The share of its layer's height a modal's card may take before its content scrolls.</summary>
    private const float ModalMaxHeightPercent = 85;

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

    /// <summary>
    /// A modal dialog as FM builds its own: the dimmed backdrop, which covers its layer and sees
    /// every key pressed in the dialog first, and on it the card with its title. The dialog's
    /// content goes into the card; <see cref="ShowModal"/> puts the backdrop on screen.
    /// </summary>
    public static (object Backdrop, object Card) CreateModal(
        this IFmUi ui,
        string name,
        string title,
        float width,
        Func<string, bool> onKey)
    {
        var backdrop = ui.Styled(ui.CreateElement(), FmClasses.ModalBackdrop);
        ui.SetName(backdrop, name);
        ui.Fill(backdrop);
        ui.OnKeyDown(backdrop, onKey);

        var card = ui.Styled(ui.CreateElement(), FmClasses.ModalCard, FmClasses.CardPadding);
        ui.SetWidth(card, width);
        ui.SetMaxHeight(card, ModalMaxHeightPercent);
        ui.Add(backdrop, card);
        ui.Add(card, ui.Styled(ui.CreateText(title), FmClasses.Heading, FmClasses.GapBelow));
        return (backdrop, card);
    }

    /// <summary>The row of buttons that ends a modal's card, in the order given.</summary>
    public static object CreateModalActions(this IFmUi ui, params object[] buttons)
    {
        var actions = ui.Styled(ui.CreateElement(), FmClasses.ModalActions, FmClasses.Row, FmClasses.Centred);
        for (var index = 0; index < buttons.Length; index++)
        {
            ui.Add(actions, index < buttons.Length - 1 ? ui.Styled(buttons[index], FmClasses.GapAfter) : buttons[index]);
        }

        return actions;
    }

    /// <summary>The layer of a UI document that FM's modal dialogs are children of, or null when the document has none.</summary>
    public static object? FindModalLayer(this IFmUi ui, object documentRoot) =>
        ui.Find(documentRoot, SelectionContract.ManagerCreation.ModalLayer);
}
