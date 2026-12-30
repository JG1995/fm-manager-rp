using System;
using System.Collections.Generic;
using System.Linq;
using FmManagerRp.Adapter.UI;

namespace FmManagerRp.Tests.TestSupport;

internal sealed class FakeFmUi : IFmUi
{
    public FakeElement Root { get; } = new();

    public object? Focused { get; private set; }

    public List<object> Removed { get; } = new();

    public List<FakeLabel> Labels { get; } = new();

    public List<FakeButton> Buttons { get; } = new();

    public List<FakeTextField> TextFields { get; } = new();

    public List<FakeElement> KeyHandlers { get; } = new();

    public object? FindRootVisualElement() => Root;

    public object CreateVisualElement() => new FakeElement();

    public object CreateLabel(string text)
    {
        var label = new FakeLabel { text = text };
        Labels.Add(label);
        return label;
    }

    public object CreateButton(string text, Action onClick)
    {
        var button = new FakeButton { text = text, Click = onClick };
        Buttons.Add(button);
        return button;
    }

    public object CreateTextField(string value)
    {
        var field = new FakeTextField { value = value };
        TextFields.Add(field);
        return field;
    }

    public object CreateScrollView() => new FakeScrollView();

    public void Add(object parent, object child)
    {
        var parentElement = (FakeElement)parent;
        var childElement = (FakeElement)child;
        childElement.Parent = parentElement;
        parentElement.Children.Add(childElement);
    }

    public void Clear(object element) => ((FakeElement)element).Children.Clear();

    public void Remove(object element)
    {
        var fake = (FakeElement)element;
        fake.Parent?.Children.Remove(fake);
        Removed.Add(element);
    }

    public void Focus(object element) => Focused = element;

    public void SetEnabled(object element, bool enabled) => ((FakeElement)element).Enabled = enabled;

    public void SubscribeKeyDown(object element, Action<string, bool> onKey)
    {
        var fake = (FakeElement)element;
        fake.KeyDown = onKey;
        KeyHandlers.Add(fake);
    }

    public void SubscribeTextField(object element, Action<string> onChanged) =>
        ((FakeTextField)element).Changed = onChanged;

    public void SetText(object element, string text)
    {
        if (element is FakeLabel label)
        {
            label.text = text;
        }
        else if (element is FakeTextField field)
        {
            field.value = text;
        }
    }

    public object GetElementProperty(object target, string name) =>
        target is FakeScrollView scroll && name == "contentContainer" ? scroll.Content : string.Empty;

    public void StyleLength(object element, string property, float value, bool percent = false)
    {
    }

    public void StyleEnum(object element, string property, string enumTypeName, string enumValue)
    {
    }

    public FakeButton FindButton(string text) => Buttons.Last(button => button.text == text);

    public void SetTextField(string value)
    {
        var field = TextFields.Last();
        field.value = value;
        field.Changed?.Invoke(value);
    }

    public void SendKey(string key, bool shift = false) =>
        KeyHandlers.Last().KeyDown?.Invoke(key, shift);

    public bool ContainsLabel(string fragment) =>
        Labels.Any(label => label.text.Contains(fragment, StringComparison.Ordinal));
}

internal class FakeElement
{
    public FakeElement? Parent { get; set; }

    public List<FakeElement> Children { get; } = new();

    public bool Enabled { get; set; } = true;

    public Action<string, bool>? KeyDown { get; set; }
}

internal sealed class FakeLabel : FakeElement
{
    public string text { get; set; } = string.Empty;
}

internal sealed class FakeButton : FakeElement
{
    public string text { get; set; } = string.Empty;

    public Action? Click { get; set; }

    public void Press() => Click?.Invoke();
}

internal sealed class FakeTextField : FakeElement
{
    public string value { get; set; } = string.Empty;

    public Action<string>? Changed { get; set; }
}

internal sealed class FakeScrollView : FakeElement
{
    public FakeElement Content { get; } = new();
}
