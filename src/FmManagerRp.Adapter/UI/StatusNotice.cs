using System;

namespace FmManagerRp.Adapter.UI;

/// <summary>
/// A notice on FM's modal layer: one text and an OK button, for an outcome that arrives when the
/// name step and its status line are gone. Built from FM's own classes like the selector, so it
/// takes FM's look, scaling and focus styling. Enter, Space and Escape close it. Main thread only.
/// </summary>
internal sealed class StatusNotice
{
    public const string ElementName = "fmrp-notice";

    private const float CardWidth = 480;

    private readonly IFmUi _ui;
    private object? _backdrop;
    private object? _text;

    public StatusNotice(IFmUi ui)
    {
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
    }

    /// <summary>
    /// Shows the text: in the notice that is on screen, or in a new one on the layer
    /// <paramref name="findModalLayer"/> answers. Without a layer nothing is drawn.
    /// </summary>
    public void Show(string text, Func<object?> findModalLayer)
    {
        ArgumentNullException.ThrowIfNull(findModalLayer);
        if (_backdrop is not null && _text is not null && _ui.IsAttached(_backdrop))
        {
            _ui.SetText(_text, text);
            return;
        }

        // FM can take down what is on its modal layer; a notice that went that way is over.
        _backdrop = null;
        _text = null;
        if (findModalLayer() is not { } layer)
        {
            return;
        }

        var (backdrop, card) = _ui.CreateModal(ElementName, "Existing person", CardWidth, OnKey);
        var body = _ui.Styled(_ui.CreateText(text), FmClasses.Body, FmClasses.PrimaryText, FmClasses.GapBelow);
        _ui.Add(card, body);
        var ok = _ui.CreateButton("OK", FmClasses.PrimaryButton, Close);
        _ui.Add(card, _ui.CreateModalActions(ok));
        _ui.ShowOnModalLayer(layer, backdrop);
        _backdrop = backdrop;
        _text = body;
        _ui.Focus(ok);
    }

    public void Close()
    {
        if (_backdrop is null)
        {
            return;
        }

        // Forgotten only once it is gone: a removal that failed can be tried again.
        _ui.RemoveModal(_backdrop);
        _backdrop = null;
        _text = null;
    }

    private bool OnKey(string key)
    {
        if (key is not ("Return" or "KeypadEnter" or "Space" or "Escape"))
        {
            return false;
        }

        Close();
        return true;
    }
}
