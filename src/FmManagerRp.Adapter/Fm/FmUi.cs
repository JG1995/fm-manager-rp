using System;
using System.Collections.Generic;
using System.Reflection;
using FmManagerRp.Adapter.UI;

namespace FmManagerRp.Adapter.Fm;

/// <summary>FM's UI Toolkit, called by reflection through the members <see cref="FmUiTypes"/> resolved.</summary>
internal sealed class FmUi : IFmUi
{
    private readonly FmUiTypes _types;

    public FmUi(FmUiTypes types)
    {
        _types = types ?? throw new ArgumentNullException(nameof(types));
    }

    public IReadOnlyList<object> FindDocumentRoots()
    {
        var roots = new List<object>();
        var documentType = _types.Il2CppTypeOf.Invoke(null, new object[] { _types.Document });
        var documents = _types.FindObjectsOfType.Invoke(null, new[] { documentType });
        foreach (var found in Il2CppSequence.Enumerate(documents))
        {
            var document = _types.AsDocument.Invoke(found, null);
            if (document is not null && _types.DocumentRoot.Invoke(document, null) is { } root)
            {
                roots.Add(root);
            }
        }

        return roots;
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
        var handler = ClickHandler(_types.ClickArgument, onClick);
        _types.AddClicked.Invoke(button, new[] { _types.ToClickHandler.Invoke(null, new object[] { handler }) });
        return button;
    }

    /// <summary>
    /// The managed handler of a click: the action itself where a click carries nothing, otherwise a
    /// delegate that takes the click's event, as the game's own delegate type requires, and calls the action.
    /// </summary>
    internal static Delegate ClickHandler(Type? argument, Action onClick) =>
        argument is null ? onClick : Receiver(argument, _ => onClick());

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

    public (float Width, float Height) SizeOnScreen(object element)
    {
        var bound = _types.WorldBound.Invoke(element, null)!;
        return ((float)_types.RectWidth.Invoke(bound, null)!, (float)_types.RectHeight.Invoke(bound, null)!);
    }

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
        var received = Receiver(binding.Event, handler);
        binding.Register.Invoke(element, new[] { binding.ToCallback.Invoke(null, new object[] { received }), phase });
    }

    /// <summary>A delegate that takes one argument of the given type, as the game's delegate types require, and passes it on untyped.</summary>
    private static Delegate Receiver(Type argument, Action<object> handler)
    {
        var listener = typeof(Listener<>).MakeGenericType(argument);
        return Delegate.CreateDelegate(
            typeof(Action<>).MakeGenericType(argument),
            Activator.CreateInstance(listener, handler),
            listener.GetMethod(nameof(Listener<object>.Receive))!);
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
