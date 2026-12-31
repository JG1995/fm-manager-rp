using System;
using System.Collections.Generic;

namespace FmManagerRp.Adapter.UI;

/// <summary>
/// The things the plugin does with FM's UI Toolkit tree. Elements are FM's own objects: they are
/// only ever passed back in. Every call is made on the game's main thread.
/// </summary>
internal interface IFmUi
{
    /// <summary>The roots of the UI documents FM has open. FM keeps its screens in more than one.</summary>
    IReadOnlyList<object> FindDocumentRoots();

    object CreateElement();

    /// <summary>A text in FM's own text control.</summary>
    object CreateText(string text);

    /// <summary>An empty button of FM's own kind; its label is added as a child, as FM's buttons have theirs.</summary>
    object CreateButton(Action onClick);

    object CreateTextField(Action<string> onChanged);

    object CreateScrollView();

    void Add(object parent, object child);

    void Insert(object parent, int index, object child);

    void Remove(object element);

    void Clear(object element);

    /// <summary>The first descendant with that name, or null.</summary>
    object? Find(object element, string name);

    object? Parent(object element);

    IReadOnlyList<object> Children(object element);

    /// <summary>The position of <paramref name="child"/> among the children of <paramref name="parent"/>, or -1.</summary>
    int IndexOf(object parent, object child);

    /// <summary>Whether the element is still part of a tree FM draws.</summary>
    bool IsAttached(object element);

    /// <summary>
    /// The width and height the element takes on screen, in pixels: zero while it is not laid out
    /// yet, and for an element that is not displayed.
    /// </summary>
    (float Width, float Height) SizeOnScreen(object element);

    string Name(object element);

    void SetName(object element, string name);

    void AddClass(object element, string className);

    void SetClass(object element, string className, bool enabled);

    void SetText(object text, string value);

    void SetEnabled(object element, bool enabled);

    /// <summary>Shows the element or takes it out of the layout.</summary>
    void SetDisplayed(object element, bool displayed);

    /// <summary>Lays the element over the whole of its parent.</summary>
    void Fill(object element);

    void SetWidth(object element, float pixels);

    void SetMaxHeight(object element, float percent);

    void Focus(object element);

    void ScrollTo(object scrollView, object child);

    /// <summary>
    /// Sees every key pressed while the focus is inside the element, before the focused control
    /// does. A key the handler says it handled goes no further.
    /// </summary>
    void OnKeyDown(object element, Func<string, bool> onKey);
}
