using System;
using System.Collections.Generic;
using System.Text;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Adapter.UI;

/// <summary>
/// FM-native selector controls built with the game's own UI Toolkit elements. It renders the
/// core selector snapshot on Label, Button, TextField, and ScrollView controls, keeps ordinary
/// layout scaling with the game panel, and forwards keyboard and control actions to the core
/// controller without custom styling.
/// </summary>
public sealed class NativeExistingPersonSelectorView : IExistingPersonSelectorView
{
    private readonly IFmUi _ui;
    private readonly object _root;
    private readonly Action<ExistingPersonSelectionResult> _onClosed;
    private readonly List<object> _resultButtons = new();
    private object? _overlay;
    private object? _search;
    private object? _message;
    private object? _results;
    private object? _preview;
    private object? _confirm;
    private object? _back;
    private object? _cancel;
    private object? _status;
    private bool _built;
    private bool _closed;
    private SelectorFocus? _lastFocus;
    private int _lastFocusedResultIndex = -1;
    private object? _lastFocusedControl;

    internal NativeExistingPersonSelectorView(
        IFmUi ui,
        object root,
        Action<ExistingPersonSelectionResult> onClosed)
    {
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _root = root ?? throw new ArgumentNullException(nameof(root));
        _onClosed = onClosed ?? throw new ArgumentNullException(nameof(onClosed));
    }

    public ExistingPersonSelectorController? Controller { get; set; }

    public void Render(SelectorSnapshot snapshot)
    {
        if (_closed || snapshot is null)
        {
            return;
        }

        EnsureBuilt();
        _ui.SetText(_search!, snapshot.SearchText);
        _ui.SetText(
            _message!,
            snapshot.Error ?? snapshot.Message ?? DefaultMessage(snapshot));
        RenderResults(snapshot);
        RenderPreview(snapshot.Preview);
        _ui.SetEnabled(_confirm!, snapshot.Mode == SelectorMode.Preview);
        _ui.SetEnabled(_back!, snapshot.Mode == SelectorMode.Preview);
        ApplyFocus(snapshot);
    }

    public void Close(ExistingPersonSelectionResult result)
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        if (_overlay is not null)
        {
            _ui.Remove(_overlay);
        }

        _onClosed(result);
    }

    private void EnsureBuilt()
    {
        if (_built)
        {
            return;
        }

        _built = true;
        _overlay = _ui.CreateVisualElement();
        _ui.StyleEnum(_overlay, "position", "Position", "Absolute");
        _ui.StyleLength(_overlay, "left", 0);
        _ui.StyleLength(_overlay, "top", 0);
        _ui.StyleLength(_overlay, "width", 100, percent: true);
        _ui.StyleLength(_overlay, "height", 100, percent: true);
        _ui.StyleEnum(_overlay, "flexDirection", "FlexDirection", "Column");
        _ui.StyleLength(_overlay, "paddingLeft", 24);
        _ui.StyleLength(_overlay, "paddingRight", 24);
        _ui.StyleLength(_overlay, "paddingTop", 24);
        _ui.StyleLength(_overlay, "paddingBottom", 24);

        _ui.Add(_overlay, _ui.CreateLabel("Use Existing Person"));
        _search = _ui.CreateTextField(string.Empty);
        _ui.SubscribeTextField(_search, OnSearchChanged);
        _ui.Add(_overlay, _search);
        _message = _ui.CreateLabel(string.Empty);
        _ui.Add(_overlay, _message);

        _results = _ui.CreateVisualElement();
        _ui.StyleEnum(_results, "flexDirection", "FlexDirection", "Column");
        _ui.StyleLength(_results, "flexGrow", 1);
        _ui.Add(_overlay, _results);

        _preview = _ui.CreateVisualElement();
        _ui.StyleEnum(_preview, "flexDirection", "FlexDirection", "Column");
        _ui.StyleLength(_preview, "flexGrow", 1);
        _ui.Add(_overlay, _preview);

        _confirm = _ui.CreateButton("Confirm selection", () => Activate(SelectorCommand.Confirm));
        _back = _ui.CreateButton("Back to results", () => Activate(SelectorCommand.Back));
        _cancel = _ui.CreateButton("Cancel", () => Activate(SelectorCommand.Cancel));
        var actions = _ui.CreateVisualElement();
        _ui.StyleEnum(actions, "flexDirection", "FlexDirection", "Row");
        _ui.Add(actions, _confirm);
        _ui.Add(actions, _back);
        _ui.Add(actions, _cancel);
        _ui.Add(_overlay, actions);

        _status = _ui.CreateLabel(string.Empty);
        _ui.Add(_overlay, _status);
        _ui.SubscribeKeyDown(_overlay, OnKey);
        _ui.Add(_root, _overlay);
    }

    private void RenderResults(SelectorSnapshot snapshot)
    {
        _ui.Clear(_results!);
        _resultButtons.Clear();
        if (snapshot.Mode == SelectorMode.Preview)
        {
            return;
        }

        var scroll = _ui.CreateScrollView();
        _ui.StyleLength(scroll, "flexGrow", 1);
        var content = _ui.GetElementProperty(scroll, "contentContainer");
        _ui.Add(_results!, scroll);
        for (var index = 0; index < snapshot.Results.Count; index++)
        {
            var result = snapshot.Results[index];
            var capturing = index;
            var marker = index == snapshot.FocusedResultIndex ? "> " : string.Empty;
            var button = _ui.CreateButton(
                marker + result.DisplayName + " — " + result.RoleContext,
                () => ChooseResult(capturing));
            _resultButtons.Add(button);
            _ui.Add(content, button);
        }
    }

    private void RenderPreview(PersonPreview? preview)
    {
        _ui.Clear(_preview!);
        if (preview is null)
        {
            return;
        }

        var identity = preview.Identity;
        var name = string.IsNullOrWhiteSpace(identity.CommonName)
            ? identity.FirstName + " " + identity.SecondName
            : identity.CommonName + " (" + identity.FirstName + " " + identity.SecondName + ")";
        _ui.Add(_preview!, _ui.CreateLabel(name + "  UID " + identity.Uid));
        _ui.Add(_preview!, _ui.CreateLabel(preview.RoleContext));

        _ui.Add(_preview!, _ui.CreateLabel("Playing history"));
        if (preview.PlayingHistoryIsEmpty)
        {
            _ui.Add(_preview!, _ui.CreateLabel("No playing history is recorded for this person."));
        }
        else
        {
            foreach (var entry in preview.History.Playing)
            {
                _ui.Add(
                    _preview!,
                    _ui.CreateLabel(
                        entry.Year + "  " + entry.Club + "  " + entry.Division
                        + "  Apps " + entry.Appearances + "  Goals " + entry.Goals));
            }
        }

        _ui.Add(_preview!, _ui.CreateLabel("Non-playing history"));
        if (preview.NonPlayingHistoryIsEmpty)
        {
            _ui.Add(_preview!, _ui.CreateLabel("No non-playing history is recorded for this person."));
        }
        else
        {
            foreach (var entry in preview.History.NonPlaying)
            {
                _ui.Add(_preview!, _ui.CreateLabel(entry.Year + "  " + entry.Role + "  " + entry.Club));
            }
        }
    }

    private void ApplyFocus(SelectorSnapshot snapshot)
    {
        object target;
        var resultIndex = -1;
        switch (snapshot.Focus)
        {
            case SelectorFocus.PreviewConfirm:
                target = _confirm!;
                break;
            case SelectorFocus.PreviewBack:
                target = _back!;
                break;
            case SelectorFocus.CancelAction:
                target = _cancel!;
                break;
            case SelectorFocus.ResultsList:
                resultIndex = _resultButtons.Count == 0
                    ? -1
                    : Math.Min(Math.Max(snapshot.FocusedResultIndex, 0), _resultButtons.Count - 1);
                target = resultIndex >= 0 ? _resultButtons[resultIndex] : _search!;
                break;
            default:
                target = _search!;
                break;
        }

        if (ReferenceEquals(target, _lastFocusedControl)
            && _lastFocus == snapshot.Focus
            && _lastFocusedResultIndex == resultIndex
            && snapshot.Focus != SelectorFocus.SearchInput)
        {
            return;
        }

        _lastFocus = snapshot.Focus;
        _lastFocusedResultIndex = resultIndex;
        _lastFocusedControl = target;
        _ui.Focus(target);
    }

    private void OnSearchChanged(string value)
    {
        if (Controller is { IsClosed: false } controller
            && !string.Equals(controller.Snapshot.SearchText, value, StringComparison.Ordinal))
        {
            controller.SetSearchText(value);
        }
    }

    private void OnKey(string keyName, bool shift)
    {
        if (Controller is not { IsClosed: false } controller)
        {
            return;
        }

        switch (keyName)
        {
            case "Tab":
                controller.HandleKey(SelectorInputKey.Tab, shift);
                break;
            case "Return":
            case "Enter":
            case "KeypadEnter":
                controller.HandleKey(SelectorInputKey.Enter);
                break;
            case "Escape":
                controller.HandleKey(SelectorInputKey.Escape);
                break;
            case "UpArrow":
                controller.HandleKey(SelectorInputKey.UpArrow);
                break;
            case "DownArrow":
                controller.HandleKey(SelectorInputKey.DownArrow);
                break;
            default:
                break;
        }
    }

    private void ChooseResult(int index)
    {
        if (Controller is not { IsClosed: false } controller)
        {
            return;
        }

        var snapshot = controller.Snapshot;
        if (snapshot.Focus == SelectorFocus.CancelAction)
        {
            controller.Execute(SelectorCommand.FocusNext);
        }

        for (var attempt = 0; attempt < Math.Abs(snapshot.FocusedResultIndex - index) + 2; attempt++)
        {
            snapshot = controller.Snapshot;
            if (snapshot.FocusedResultIndex == index && snapshot.Mode != SelectorMode.Preview)
            {
                controller.HandleKey(SelectorInputKey.Enter);
                return;
            }

            controller.HandleKey(
                snapshot.FocusedResultIndex < index ? SelectorInputKey.DownArrow : SelectorInputKey.UpArrow);
        }
    }

    private void Activate(SelectorCommand command)
    {
        if (Controller is { IsClosed: false } controller)
        {
            controller.Execute(command);
        }
    }

    private static string DefaultMessage(SelectorSnapshot snapshot)
    {
        if (snapshot.Mode == SelectorMode.Preview)
        {
            return "Review the selected person, then confirm to fill the manager fields.";
        }

        if (snapshot.Mode == SelectorMode.Browse && snapshot.HasResults)
        {
            return snapshot.Results.Count + " eligible real people. Type to filter, use Up/Down and Enter.";
        }

        return "Type to search, use Tab and Up/Down to move, Enter to choose, Escape to cancel.";
    }
}
