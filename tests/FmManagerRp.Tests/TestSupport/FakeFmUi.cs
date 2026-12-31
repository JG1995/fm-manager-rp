using System;
using System.Collections.Generic;
using System.Linq;
using FmManagerRp.Adapter.UI;

namespace FmManagerRp.Tests.TestSupport;

/// <summary>FM's UI tree, held in memory: it records what the plugin builds and lets a test act as the user.</summary>
internal sealed class FakeFmUi : IFmUi
{
    /// <summary>The root of the document a test builds its screen in; null while the game shows no such document.</summary>
    public FakeElement? Root { get; set; } = new(FakeKind.Element) { IsDocumentRoot = true };

    /// <summary>The roots of FM's other documents, which the game lists before <see cref="Root"/>.</summary>
    public List<FakeElement> OtherDocuments { get; } = new();

    public FakeElement? Focused { get; private set; }

    /// <summary>Every element that was given the focus, in order.</summary>
    public List<FakeElement> FocusLog { get; } = new();

    public List<FakeElement> ScrolledTo { get; } = new();

    /// <summary>
    /// What a call throws instead of doing its work, by the name of the <see cref="IFmUi"/> member:
    /// Find, Remove, SetText or SetDisplayed. Every call into the game can fail this way.
    /// </summary>
    public Dictionary<string, Exception> Failures { get; } = new();

    public IReadOnlyList<object> FindDocumentRoots() =>
        Root is null ? OtherDocuments : OtherDocuments.Append(Root).ToArray();

    public object CreateElement() => new FakeElement(FakeKind.Element);

    public object CreateText(string text) => new FakeElement(FakeKind.Text) { Text = text };

    public object CreateButton(Action onClick) => new FakeElement(FakeKind.Button) { Click = onClick };

    /// <summary>A text field as UI Toolkit builds one: the box the text is typed in is a child with a fixed name.</summary>
    public object CreateTextField(Action<string> onChanged) =>
        new FakeElement(FakeKind.TextField) { Changed = onChanged }
            .Add(new FakeElement(FakeKind.Element) { Name = "unity-text-input" });

    public object CreateScrollView() => new FakeElement(FakeKind.ScrollView);

    public void Add(object parent, object child) => Insert(parent, ((FakeElement)parent).Children.Count, child);

    public void Insert(object parent, int index, object child)
    {
        var element = (FakeElement)child;
        Detach(element);
        element.Parent = (FakeElement)parent;
        element.Parent.Children.Insert(index, element);
    }

    public void Remove(object element)
    {
        FailIfAsked(nameof(Remove));
        Detach((FakeElement)element);
    }

    public void Clear(object element)
    {
        foreach (var child in ((FakeElement)element).Children.ToArray())
        {
            Detach(child);
        }
    }

    public object? Find(object element, string name)
    {
        FailIfAsked(nameof(Find));
        return ((FakeElement)element).Find(name);
    }

    public object? Parent(object element) => ((FakeElement)element).Parent;

    public IReadOnlyList<object> Children(object element) => ((FakeElement)element).Children;

    public int IndexOf(object parent, object child) => ((FakeElement)parent).Children.IndexOf((FakeElement)child);

    public bool IsAttached(object element) => ((FakeElement)element).IsAttached;

    /// <summary>The whole screen for an element the user sees, nothing for one that is not displayed.</summary>
    public (float Width, float Height) SizeOnScreen(object element)
    {
        FailIfAsked(nameof(SizeOnScreen));
        return ((FakeElement)element).IsShown ? (1920, 1080) : (0, 0);
    }

    public string Name(object element) => ((FakeElement)element).Name;

    public void SetName(object element, string name) => ((FakeElement)element).Name = name;

    public void AddClass(object element, string className) => SetClass(element, className, enabled: true);

    public void SetClass(object element, string className, bool enabled)
    {
        var classes = ((FakeElement)element).Classes;
        classes.Remove(className);
        if (enabled)
        {
            classes.Add(className);
        }
    }

    public void SetText(object text, string value)
    {
        FailIfAsked(nameof(SetText));
        var element = (FakeElement)text;
        if (element.Kind != FakeKind.Text)
        {
            throw new InvalidOperationException("Only a text control has a text to set.");
        }

        element.Text = value;
    }

    public void SetEnabled(object element, bool enabled) => ((FakeElement)element).Enabled = enabled;

    public void SetDisplayed(object element, bool displayed)
    {
        FailIfAsked(nameof(SetDisplayed));
        ((FakeElement)element).Displayed = displayed;
    }

    public void Fill(object element) => ((FakeElement)element).FillsParent = true;

    public void SetWidth(object element, float pixels) => ((FakeElement)element).Width = pixels;

    public void SetMaxHeight(object element, float percent) => ((FakeElement)element).MaxHeightPercent = percent;

    public void Focus(object element)
    {
        Focused = (FakeElement)element;
        FocusLog.Add(Focused);
    }

    public void ScrollTo(object scrollView, object child)
    {
        var scroll = (FakeElement)scrollView;
        var element = (FakeElement)child;
        if (scroll.Kind != FakeKind.ScrollView || !scroll.Descendants().Contains(element))
        {
            throw new InvalidOperationException("A scroll view only scrolls to an element inside it.");
        }

        ScrolledTo.Add(element);
    }

    public void OnKeyDown(object element, Func<string, bool> onKey) => ((FakeElement)element).KeyDown = onKey;

    private static void Detach(FakeElement element)
    {
        element.Parent?.Children.Remove(element);
        element.Parent = null;
    }

    private void FailIfAsked(string member)
    {
        if (Failures.TryGetValue(member, out var failure))
        {
            throw failure;
        }
    }

    /// <summary>
    /// Presses a key while <paramref name="focused"/> has the focus: the handlers on the way down to
    /// it see the key, outermost first, until one handles it. Returns whether one did.
    /// </summary>
    public static bool PressKey(FakeElement focused, string key)
    {
        var path = new List<FakeElement>();
        for (var element = focused; element is not null; element = element.Parent)
        {
            path.Insert(0, element);
        }

        return path.Any(element => element.KeyDown?.Invoke(key) == true);
    }
}

internal enum FakeKind
{
    Element,
    Text,
    Button,
    TextField,
    ScrollView,
}

internal sealed class FakeElement
{
    public FakeElement(FakeKind kind)
    {
        Kind = kind;
    }

    public FakeKind Kind { get; }

    public string Name { get; set; } = string.Empty;

    public bool IsDocumentRoot { get; init; }

    public FakeElement? Parent { get; set; }

    public List<FakeElement> Children { get; } = new();

    public List<string> Classes { get; } = new();

    public string Text { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public bool Displayed { get; set; } = true;

    public bool FillsParent { get; set; }

    public float? Width { get; set; }

    public float? MaxHeightPercent { get; set; }

    public Action? Click { get; init; }

    public Action<string>? Changed { get; init; }

    public Func<string, bool>? KeyDown { get; set; }

    public bool IsAttached => IsDocumentRoot || Parent is { IsAttached: true };

    /// <summary>Whether the user sees the element: it is on screen and neither it nor an ancestor is taken out of the layout.</summary>
    public bool IsShown => IsAttached && IsDisplayedInTree;

    private bool IsDisplayedInTree => Displayed && (Parent is null || Parent.IsDisplayedInTree);

    /// <summary>The text the user reads in this element: its own, and for a button that of its label.</summary>
    public string Label => Kind == FakeKind.Text ? Text : string.Concat(Descendants().Select(child => child.Text));

    public FakeElement Add(FakeElement child)
    {
        child.Parent = this;
        Children.Add(child);
        return this;
    }

    /// <summary>Every element below this one, in document order.</summary>
    public IEnumerable<FakeElement> Descendants() =>
        Children.SelectMany(child => new[] { child }.Concat(child.Descendants()));

    public FakeElement? Find(string name) => Descendants().FirstOrDefault(element => element.Name == name);

    public bool HasClass(string className) => Classes.Contains(className);

    /// <summary>The texts the user reads below this element, in order.</summary>
    public IReadOnlyList<string> ShownTexts() =>
        Descendants()
            .Where(element => element.Kind == FakeKind.Text && element.IsShown && element.Text.Length > 0)
            .Select(element => element.Text)
            .ToArray();

    public IReadOnlyList<FakeElement> ShownButtons() =>
        Descendants().Where(element => element.Kind == FakeKind.Button && element.IsShown).ToArray();

    public FakeElement Button(string label) => ShownButtons().Single(button => button.Label == label);

    /// <summary>Clicks the button as the user would; a button the user cannot click fails the test.</summary>
    public void Press()
    {
        if (Kind != FakeKind.Button || !IsShown || !Enabled)
        {
            throw new InvalidOperationException($"'{Label}' is not a button the user can press.");
        }

        Click!();
    }

    /// <summary>Types into the text field as the user would.</summary>
    public void Type(string text)
    {
        if (Kind != FakeKind.TextField || !IsShown || !Enabled)
        {
            throw new InvalidOperationException("This is not a text field the user can type in.");
        }

        Text = text;
        Changed!(text);
    }
}
