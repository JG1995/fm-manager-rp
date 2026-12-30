using System;
using System.Collections.Generic;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Selection;

public sealed class PersonSelectorSession
{
    private const string EmptyBrowseMessage = "No eligible real people are available in this career.";
    private const string NoResultsMessage = "No eligible real people match this search.";

    private readonly IReadOnlyList<PersonCandidate> _candidates;
    private readonly string? _sourceError;
    private string _searchText = string.Empty;
    private SelectorMode _mode;
    private IReadOnlyList<PersonSearchResult> _results = Array.Empty<PersonSearchResult>();
    private IReadOnlyList<ExcludedPerson> _excluded = Array.Empty<ExcludedPerson>();
    private int _focusedIndex;
    private SelectorFocus _focus = SelectorFocus.SearchInput;
    private PersonPreview? _preview;
    private string? _message;
    private string? _transientError;
    private SelectorOutcome? _outcome;

    public PersonSelectorSession(IReadOnlyList<PersonCandidate> candidates, string? sourceError = null)
    {
        _candidates = candidates ?? throw new ArgumentNullException(nameof(candidates));
        _sourceError = string.IsNullOrWhiteSpace(sourceError) ? null : sourceError;
        if (_sourceError is not null)
        {
            _mode = SelectorMode.Unavailable;
            _focus = SelectorFocus.CancelAction;
            return;
        }

        ApplySearch(resetIndex: true);
    }

    public SelectorSnapshot Snapshot => new(
        _mode,
        _searchText,
        _results,
        _focusedIndex,
        _focus,
        _mode == SelectorMode.Preview ? _preview : null,
        _message,
        _transientError ?? _sourceError,
        _excluded);

    public SelectorOutcome? Outcome => _outcome;

    public void SetSearchText(string? text)
    {
        if (_outcome is not null)
        {
            return;
        }

        _searchText = text ?? string.Empty;
        if (_sourceError is not null)
        {
            return;
        }

        _preview = null;
        _transientError = null;
        _focus = SelectorFocus.SearchInput;
        ApplySearch(resetIndex: true);
    }

    public void Execute(SelectorCommand command)
    {
        if (_outcome is not null)
        {
            return;
        }

        _transientError = null;
        switch (command)
        {
            case SelectorCommand.FocusNext:
                MoveFocus(1);
                break;
            case SelectorCommand.FocusPrevious:
                MoveFocus(-1);
                break;
            case SelectorCommand.SelectNextResult:
                MoveResult(1);
                break;
            case SelectorCommand.SelectPreviousResult:
                MoveResult(-1);
                break;
            case SelectorCommand.Activate:
                Activate();
                break;
            case SelectorCommand.Back:
                Back();
                break;
            case SelectorCommand.Cancel:
                _outcome = SelectorOutcome.CreateCancelled();
                break;
            case SelectorCommand.Confirm:
                Confirm();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(command), command, "Unsupported selector command.");
        }
    }

    public void RejectConfirmation(string error)
    {
        if (_outcome is not null || _mode != SelectorMode.Preview)
        {
            return;
        }

        _transientError = string.IsNullOrWhiteSpace(error)
            ? "The selected person could not be confirmed."
            : error;
    }

    public void ConfirmSelection(PersonRecord person)
    {
        ArgumentNullException.ThrowIfNull(person);

        if (_outcome is not null || _mode != SelectorMode.Preview || _preview is null)
        {
            return;
        }

        if (person.Identity.Uid != _preview.Uid)
        {
            RejectConfirmation("The confirmed person does not match the previewed person.");
            return;
        }

        _outcome = SelectorOutcome.CreateConfirmed(person);
    }

    private void ApplySearch(bool resetIndex)
    {
        var outcome = PersonSearchQuery.Search(_candidates, _searchText);
        _results = outcome.Results;
        _excluded = outcome.Excluded;
        if (resetIndex)
        {
            _focusedIndex = 0;
        }
        else if (_results.Count == 0)
        {
            _focusedIndex = 0;
        }
        else if (_focusedIndex >= _results.Count)
        {
            _focusedIndex = _results.Count - 1;
        }

        SetResultsMode();
    }

    private void SetResultsMode()
    {
        if (string.IsNullOrWhiteSpace(_searchText))
        {
            _mode = SelectorMode.Browse;
            _message = _results.Count == 0 ? EmptyBrowseMessage : null;
            return;
        }

        if (_results.Count == 0)
        {
            _mode = SelectorMode.NoResults;
            _message = NoResultsMessage;
            return;
        }

        _mode = SelectorMode.Results;
        _message = null;
    }

    private void MoveFocus(int delta)
    {
        var order = FocusOrder();
        var current = Array.IndexOf(order, _focus);
        if (current < 0)
        {
            _focus = order[0];
            return;
        }

        var next = (current + delta + order.Length) % order.Length;
        _focus = order[next];
    }

    private SelectorFocus[] FocusOrder()
    {
        if (_mode == SelectorMode.Unavailable)
        {
            return new[] { SelectorFocus.CancelAction };
        }

        if (_mode == SelectorMode.Preview)
        {
            return new[] { SelectorFocus.PreviewConfirm, SelectorFocus.PreviewBack };
        }

        if (_results.Count > 0)
        {
            return new[] { SelectorFocus.SearchInput, SelectorFocus.ResultsList, SelectorFocus.CancelAction };
        }

        return new[] { SelectorFocus.SearchInput, SelectorFocus.CancelAction };
    }

    private void MoveResult(int delta)
    {
        if (_mode is SelectorMode.Preview or SelectorMode.Unavailable || _results.Count == 0)
        {
            return;
        }

        if (_focus == SelectorFocus.CancelAction)
        {
            return;
        }

        var next = _focusedIndex + delta;
        if (next < 0)
        {
            next = 0;
        }
        else if (next >= _results.Count)
        {
            next = _results.Count - 1;
        }

        _focusedIndex = next;
    }

    private void Confirm()
    {
        if (_mode == SelectorMode.Preview && _preview is not null)
        {
            _outcome = SelectorOutcome.CreateConfirmed(_preview.Person);
        }
    }

    private void Activate()
    {
        if (_mode == SelectorMode.Unavailable)
        {
            if (_focus == SelectorFocus.CancelAction)
            {
                _outcome = SelectorOutcome.CreateCancelled();
            }

            return;
        }

        if (_mode == SelectorMode.Preview)
        {
            if (_focus == SelectorFocus.PreviewBack)
            {
                Back();
                return;
            }

            if (_focus == SelectorFocus.PreviewConfirm && _preview is not null)
            {
                _outcome = SelectorOutcome.CreateConfirmed(_preview.Person);
            }

            return;
        }

        if (_focus == SelectorFocus.CancelAction)
        {
            _outcome = SelectorOutcome.CreateCancelled();
            return;
        }

        if (_results.Count == 0)
        {
            return;
        }

        _preview = PersonPreview.FromSearchResult(_results[_focusedIndex]);
        _mode = SelectorMode.Preview;
        _focus = SelectorFocus.PreviewConfirm;
        _message = null;
    }

    private void Back()
    {
        if (_mode != SelectorMode.Preview)
        {
            return;
        }

        _preview = null;
        _transientError = null;
        SetResultsMode();
        _focus = _results.Count > 0 ? SelectorFocus.ResultsList : SelectorFocus.SearchInput;
    }
}
