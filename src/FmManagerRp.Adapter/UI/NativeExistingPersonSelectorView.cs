using System;
using System.Collections.Generic;
using System.Globalization;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Adapter.UI;

/// <summary>
/// The selector as a modal dialog on FM's own modal layer, built from FM's controls and USS
/// classes so it takes FM's look, scaling and focus styling. UI Toolkit moves the focus (Tab,
/// Enter and Space on a button); the view adds only Escape, and Up, Down and Enter in the search
/// field. Main thread only.
/// </summary>
internal sealed class NativeExistingPersonSelectorView : IExistingPersonSelectorView
{
    private const float CardWidth = 720;
    private const float CardMaxHeightPercent = 85;

    private readonly IFmUi _ui;
    private readonly object _root;
    private readonly List<object> _rows = new();
    private ExistingPersonSelectorController? _controller;
    private object? _backdrop;
    private object _search = null!;
    private object _error = null!;
    private object _message = null!;
    private object _results = null!;
    private object _preview = null!;
    private object _cancel = null!;
    private object _back = null!;
    private object _confirm = null!;
    private IReadOnlyList<PersonSearchResult>? _shownResults;
    private PersonPreview? _shownPreview;
    private int _highlightedRow = -1;
    private object? _focused;
    private bool _inPreview;
    private bool _closed;

    /// <param name="root">The root of FM's UI document; the dialog goes on FM's modal layer below it.</param>
    public NativeExistingPersonSelectorView(IFmUi ui, object root)
    {
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _root = root ?? throw new ArgumentNullException(nameof(root));
    }

    /// <summary>Names the controller the user's input goes to.</summary>
    public void Bind(ExistingPersonSelectorController controller) =>
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));

    public void Render(SelectorSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (_closed)
        {
            return;
        }

        _backdrop ??= Build();
        _inPreview = snapshot.Mode is SelectorMode.Preview or SelectorMode.Confirming;
        _ui.SetDisplayed(_search, !_inPreview && snapshot.Mode != SelectorMode.Unavailable);
        Show(_error, snapshot.Error);
        Show(_message, MessageFor(snapshot));
        RenderResults(snapshot);
        RenderPreview(snapshot.Preview);
        _ui.SetDisplayed(_back, _inPreview);
        _ui.SetDisplayed(_confirm, _inPreview);
        _ui.SetEnabled(_confirm, !snapshot.IsBusy);
        PlaceFocus(snapshot.Mode);
    }

    public void Close()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        if (_backdrop is not null)
        {
            _ui.Remove(_backdrop);
        }
    }

    private static string? MessageFor(SelectorSnapshot snapshot) => snapshot.Mode switch
    {
        SelectorMode.Searching => "Searching…",
        SelectorMode.LoadingPreview => "Reading the selected person…",
        SelectorMode.Confirming => "Checking the selected person…",
        SelectorMode.Preview => "Confirm to fill manager creation from this person.",
        _ => snapshot.Message,
    };

    private object Build()
    {
        var backdrop = Styled(_ui.CreateElement(), FmClasses.ModalBackdrop);
        _ui.SetName(backdrop, "fmrp-selector");
        _ui.Fill(backdrop);
        _ui.OnKeyDown(backdrop, OnKey);

        var card = Styled(_ui.CreateElement(), FmClasses.ModalCard, FmClasses.CardPadding);
        _ui.SetWidth(card, CardWidth);
        _ui.SetMaxHeight(card, CardMaxHeightPercent);
        _ui.Add(backdrop, card);

        _ui.Add(card, Styled(_ui.CreateText("Use Existing Person"), FmClasses.Heading, FmClasses.GapBelow));

        _search = Named("fmrp-selector-search", _ui.CreateTextField(text => _controller?.SetSearchText(text)));
        Styled(_search, FmClasses.EditBoxField, FmClasses.Stretch, FmClasses.GapBelow);
        if (_ui.Find(_search, FmClasses.TextFieldInputName) is { } input)
        {
            _ui.AddClass(input, FmClasses.EditBox);
        }

        _ui.OnKeyDown(_search, OnSearchKey);
        _ui.Add(card, _search);

        _error = Named("fmrp-selector-error", _ui.CreateText(string.Empty));
        _ui.Add(card, Styled(_error, FmClasses.Body, FmClasses.PrimaryText, FmClasses.GapBelow));
        _message = Named("fmrp-selector-message", _ui.CreateText(string.Empty));
        _ui.Add(card, Styled(_message, FmClasses.Body, FmClasses.SecondaryText, FmClasses.GapBelow));

        _results = Named("fmrp-selector-results", _ui.CreateScrollView());
        _ui.Add(card, Styled(_results, FmClasses.Stretch, FmClasses.GapBelow));
        _preview = Named("fmrp-selector-preview", _ui.CreateScrollView());
        _ui.Add(card, Styled(_preview, FmClasses.Stretch, FmClasses.GapBelow));

        var actions = Styled(_ui.CreateElement(), FmClasses.ModalActions, FmClasses.Row, FmClasses.Centred);
        _cancel = Button("Cancel", FmClasses.SecondaryButton, () => _controller?.Execute(SelectorCommand.Cancel));
        _back = Button("Back", FmClasses.SecondaryButton, () => _controller?.Execute(SelectorCommand.Back));
        _confirm = Button("Confirm", FmClasses.PrimaryButton, () => _controller?.Execute(SelectorCommand.Confirm));
        _ui.Add(actions, Styled(_cancel, FmClasses.GapAfter));
        _ui.Add(actions, Styled(_back, FmClasses.GapAfter));
        _ui.Add(actions, _confirm);
        _ui.Add(card, actions);

        _ui.Add(_ui.Find(_root, FmClasses.ModalLayerName) ?? _root, backdrop);
        return backdrop;
    }

    private void RenderResults(SelectorSnapshot snapshot)
    {
        if (!ReferenceEquals(snapshot.Results, _shownResults))
        {
            _shownResults = snapshot.Results;
            _highlightedRow = -1;
            _rows.Clear();
            _ui.Clear(_results);
            for (var index = 0; index < snapshot.Results.Count; index++)
            {
                var result = snapshot.Results[index];
                var row = index;
                var button = Button(
                    result.DisplayName + " — " + result.RoleContext,
                    FmClasses.ListRow,
                    () => _controller?.ChooseResult(row),
                    FmClasses.Body,
                    FmClasses.PrimaryText);
                _rows.Add(Styled(button, FmClasses.Stretch));
                _ui.Add(_results, button);
            }
        }

        _ui.SetDisplayed(_results, !_inPreview && _rows.Count > 0);
        Highlight(snapshot.FocusedResultIndex);
    }

    private void Highlight(int index)
    {
        if (index == _highlightedRow || index < 0 || index >= _rows.Count)
        {
            return;
        }

        var moved = _highlightedRow >= 0;
        if (moved)
        {
            _ui.SetClass(_rows[_highlightedRow], FmClasses.SelectedRow, enabled: false);
        }

        _highlightedRow = index;
        _ui.SetClass(_rows[index], FmClasses.SelectedRow, enabled: true);
        if (moved)
        {
            // A list that was just built starts at its top, where its first row is.
            _ui.ScrollTo(_results, _rows[index]);
        }
    }

    private void RenderPreview(PersonPreview? preview)
    {
        _ui.SetDisplayed(_preview, _inPreview && preview is not null);
        if (ReferenceEquals(preview, _shownPreview))
        {
            return;
        }

        _shownPreview = preview;
        _ui.Clear(_preview);
        if (preview is null)
        {
            return;
        }

        var details = preview.Person.Details;
        AddPreviewLine(preview.DisplayName, FmClasses.Heading);
        AddDetail("Date of birth", details?.DateOfBirth);
        AddDetail("Nationality", details?.Nationality);
        AddDetail("Second nationality", details?.SecondNationality);
        AddDetail("City of birth", details?.CityOfBirth);
        AddDetail("Job", details?.Job);
        AddDetail("Club", details?.Club);

        AddPreviewLine("Playing history", FmClasses.Heading, FmClasses.GapAbove);
        if (preview.PlayingHistoryIsEmpty)
        {
            AddPreviewLine(PersonPreview.EmptyPlayingHistoryMessage, FmClasses.Body, FmClasses.SecondaryText);
        }

        foreach (var entry in preview.Person.History!.Playing)
        {
            AddPreviewLine(
                string.Join(
                    "  ",
                    entry.Season,
                    entry.Club,
                    entry.Division,
                    "Apps " + entry.Appearances.ToString(CultureInfo.InvariantCulture),
                    "Goals " + entry.Goals.ToString(CultureInfo.InvariantCulture)),
                FmClasses.Body,
                FmClasses.PrimaryText);
        }

        AddPreviewLine("Non-playing history", FmClasses.Heading, FmClasses.GapAbove);
        if (preview.NonPlayingHistoryIsEmpty)
        {
            AddPreviewLine(PersonPreview.EmptyNonPlayingHistoryMessage, FmClasses.Body, FmClasses.SecondaryText);
        }

        foreach (var entry in preview.Person.History.NonPlaying)
        {
            AddPreviewLine(string.Join("  ", entry.Period, entry.Role, entry.Club), FmClasses.Body, FmClasses.PrimaryText);
        }
    }

    private void AddDetail(string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            AddPreviewLine(label + ": " + value, FmClasses.Body, FmClasses.PrimaryText);
        }
    }

    private void AddPreviewLine(string text, params string[] classes) =>
        _ui.Add(_preview, Styled(_ui.CreateText(text), classes));

    /// <summary>
    /// Puts the focus where the mode's next input goes, once per change: the search field while
    /// listing, Confirm in the preview. Focusing the search field again would select its text, so
    /// it keeps the focus it has while results arrive.
    /// </summary>
    private void PlaceFocus(SelectorMode mode)
    {
        var target = mode switch
        {
            SelectorMode.Unavailable => _cancel,
            SelectorMode.Preview => _confirm,

            // The read under way decides where the focus goes next.
            SelectorMode.LoadingPreview or SelectorMode.Confirming => null,
            _ => _search,
        };
        if (target is not null && !ReferenceEquals(target, _focused))
        {
            _ui.Focus(target);
        }

        _focused = target;
    }

    private bool OnKey(string key)
    {
        if (key != "Escape" || _controller is null)
        {
            return false;
        }

        if (_inPreview)
        {
            _controller.Execute(SelectorCommand.Back);
        }
        else
        {
            _controller.HandleKey(SelectorInputKey.Escape);
        }

        return true;
    }

    private bool OnSearchKey(string key)
    {
        SelectorInputKey? handled = key switch
        {
            "UpArrow" => SelectorInputKey.UpArrow,
            "DownArrow" => SelectorInputKey.DownArrow,
            "Return" or "KeypadEnter" => SelectorInputKey.Enter,
            _ => null,
        };
        if (handled is null || _controller is null)
        {
            return false;
        }

        _controller.HandleKey(handled.Value);
        return true;
    }

    private void Show(object text, string? value)
    {
        _ui.SetText(text, value ?? string.Empty);
        _ui.SetDisplayed(text, !string.IsNullOrEmpty(value));
    }

    /// <summary>A button as FM builds its own: the control, and its label as a child text.</summary>
    private object Button(string label, string buttonClass, Action onClick, params string[] labelClasses)
    {
        var button = Styled(_ui.CreateButton(onClick), buttonClass);
        _ui.Add(
            button,
            Styled(
                _ui.CreateText(label),
                labelClasses.Length > 0 ? labelClasses : new[] { FmClasses.ButtonLabel, FmClasses.PrimaryText }));
        return button;
    }

    private object Named(string name, object element)
    {
        _ui.SetName(element, name);
        return element;
    }

    private object Styled(object element, params string[] classes)
    {
        foreach (var className in classes)
        {
            _ui.AddClass(element, className);
        }

        return element;
    }
}
