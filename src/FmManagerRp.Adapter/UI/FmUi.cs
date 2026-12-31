using System;
using System.Collections.Generic;
using System.Reflection;
using FmManagerRp.Adapter.Fm;

namespace FmManagerRp.Adapter.UI;

/// <summary>
/// The things the plugin does with FM's UI Toolkit tree. Elements are FM's own objects: they are
/// only ever passed back in. Every call is made on the game's main thread.
/// </summary>
internal interface IFmUi
{
    /// <summary>The root of the UI document FM's screens hang under, or null while there is none.</summary>
    object? FindRootVisualElement();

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

    /// <summary>Whether the element is part of a tree that is on screen.</summary>
    bool IsAttached(object element);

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

/// <summary>FM's UI Toolkit, called by reflection through the members <see cref="FmUiTypes"/> resolved.</summary>
internal sealed class FmUi : IFmUi
{
    private readonly FmUiTypes _types;

    public FmUi(FmUiTypes types)
    {
        _types = types ?? throw new ArgumentNullException(nameof(types));
    }

    public object? FindRootVisualElement()
    {
        // FM draws through one document; where there are more, its screens are in the largest.
        object? root = null;
        var mostChildren = -1;
        var documentType = _types.Il2CppTypeOf.Invoke(null, new object[] { _types.Document });
        var documents = _types.FindObjectsOfType.Invoke(null, new[] { documentType });
        foreach (var found in Il2CppSequence.Enumerate(documents))
        {
            var document = _types.AsDocument.Invoke(found, null);
            var candidate = document is null ? null : _types.DocumentRoot.Invoke(document, null);
            if (candidate is null)
            {
                continue;
            }

            var children = (int)_types.ChildCount.Invoke(candidate, null)!;
            if (children > mostChildren)
            {
                root = candidate;
                mostChildren = children;
            }
        }

        return root;
    }

    public object CreateElement() => _types.NewElement.Invoke(null);

    public object CreateText(string text)
    {
        var element = _types.NewText.Invoke(null);
        SetText(element, text);
        return element;
    }

    public object CreateButton(Action onClick)
    {
        var button = _types.NewButton.Invoke(null);
        _types.AddClicked.Invoke(button, new[] { _types.ToClickHandler.Invoke(null, new object[] { onClick }) });
        return button;
    }

    public object CreateTextField(Action<string> onChanged)
    {
        var field = _types.NewTextField.Invoke(null);
        Listen(
            field,
            _types.TextChanged,
            _types.BubbleUp,
            changed => onChanged(_types.ChangedText.Invoke(changed, null) as string ?? string.Empty));
        return field;
    }

    public object CreateScrollView() => _types.NewScrollView.Invoke(null);

    public void Add(object parent, object child) => _types.Add.Invoke(parent, new[] { child });

    public void Insert(object parent, int index, object child) =>
        _types.Insert.Invoke(parent, new[] { index, child });

    public void Remove(object element) => _types.RemoveFromHierarchy.Invoke(element, null);

    public void Clear(object element) => _types.Clear.Invoke(element, null);

    public object? Find(object element, string name) =>
        _types.Query.Invoke(null, new[] { element, name, null });

    public object? Parent(object element) => _types.Parent.Invoke(element, null);

    public IReadOnlyList<object> Children(object element)
    {
        var count = (int)_types.ChildCount.Invoke(element, null)!;
        var children = new List<object>(count);
        for (var index = 0; index < count; index++)
        {
            if (_types.ChildAt.Invoke(element, new object[] { index }) is { } child)
            {
                children.Add(child);
            }
        }

        return children;
    }

    public int IndexOf(object parent, object child) => (int)_types.IndexOf.Invoke(parent, new[] { child })!;

    public bool IsAttached(object element) => _types.Panel.Invoke(element, null) is not null;

    public string Name(object element) => _types.GetName.Invoke(element, null) as string ?? string.Empty;

    public void SetName(object element, string name) => _types.SetName.Invoke(element, new object[] { name });

    public void AddClass(object element, string className) =>
        _types.AddToClassList.Invoke(element, new object[] { className });

    public void SetClass(object element, string className, bool enabled) =>
        _types.EnableInClassList.Invoke(element, new object[] { className, enabled });

    public void SetText(object text, string value) => _types.SetText.Invoke(text, new object[] { value });

    public void SetEnabled(object element, bool enabled) =>
        _types.SetEnabled.Invoke(element, new object[] { enabled });

    public void SetDisplayed(object element, bool displayed) =>
        _types.SetDisplay.Invoke(
            StyleOf(element),
            new[] { _types.NewStyleDisplay.Invoke(new[] { displayed ? _types.DisplayFlex : _types.DisplayNone }) });

    public void Fill(object element)
    {
        var style = StyleOf(element);
        _types.SetPosition.Invoke(style, new[] { _types.NewStylePosition.Invoke(new[] { _types.PositionAbsolute }) });
        _types.SetLeft.Invoke(style, new[] { Length(0, _types.Pixel) });
        _types.SetTop.Invoke(style, new[] { Length(0, _types.Pixel) });
        _types.SetWidth.Invoke(style, new[] { Length(100, _types.Percent) });
        _types.SetHeight.Invoke(style, new[] { Length(100, _types.Percent) });
    }

    public void SetWidth(object element, float pixels) =>
        _types.SetWidth.Invoke(StyleOf(element), new[] { Length(pixels, _types.Pixel) });

    public void SetMaxHeight(object element, float percent) =>
        _types.SetMaxHeight.Invoke(StyleOf(element), new[] { Length(percent, _types.Percent) });

    public void Focus(object element) => _types.Focus.Invoke(element, null);

    public void ScrollTo(object scrollView, object child) => _types.ScrollTo.Invoke(scrollView, new[] { child });

    public void OnKeyDown(object element, Func<string, bool> onKey) =>
        Listen(
            element,
            _types.KeyDown,
            _types.TrickleDown,
            pressed =>
            {
                var key = _types.KeyCode.Invoke(pressed, null)?.ToString() ?? string.Empty;
                if (onKey(key))
                {
                    _types.StopPropagation.Invoke(pressed, null);
                }
            });

    private object StyleOf(object element) => _types.Style.Invoke(element, null)!;

    private object Length(float value, object unit) =>
        _types.NewStyleLength.Invoke(new[] { _types.NewLength.Invoke(new[] { value, unit }) });

    private static void Listen(object element, FmUiTypes.EventBinding binding, object phase, Action<object> handler)
    {
        var listener = typeof(Listener<>).MakeGenericType(binding.Event);
        var received = Delegate.CreateDelegate(
            typeof(Action<>).MakeGenericType(binding.Event),
            Activator.CreateInstance(listener, handler),
            listener.GetMethod(nameof(Listener<object>.Receive))!);
        binding.Register.Invoke(element, new[] { binding.ToCallback.Invoke(null, new object[] { received }), phase });
    }

    /// <summary>Receives one kind of UI event with its own type, as the game's callback requires, and passes it on untyped.</summary>
    private sealed class Listener<TEvent>
    {
        private readonly Action<object> _handler;

        public Listener(Action<object> handler)
        {
            _handler = handler;
        }

        public void Receive(TEvent received) => _handler(received!);
    }
}
