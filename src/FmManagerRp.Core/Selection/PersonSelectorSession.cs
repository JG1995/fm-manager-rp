using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Selection;

/// <summary>
/// The selector as a synchronous state machine. Reading people from FM takes several game ticks, so the
/// session never reads: after an input it may hold one <see cref="SelectorRequest"/>, and the answer
/// arrives later through the matching Complete, Fail or Reject method. A newer request supersedes an
/// older one, and an answer to a superseded request is ignored.
/// </summary>
public sealed class PersonSelectorSession
{
    private const string BrowseHint = "Type at least two letters of a name to search the people in this career.";
    private const string NoResultsMessage = "No eligible real people match this search.";

    private const string NoEligibleAmongFirstMatchesMessage =
        "None of the first matches is an eligible real person. Refine the search to narrow them.";

    private string _searchText = string.Empty;

    // The query that is being searched, or whose results or failure are shown; null while there is none.
    private string? _query;
    private SelectorMode _mode = SelectorMode.Browse;
    private IReadOnlyList<PersonSearchResult> _results = Array.Empty<PersonSearchResult>();
    private IReadOnlyList<ExcludedPerson> _excluded = Array.Empty<ExcludedPerson>();
    private bool _truncated;
    private int _focusedIndex;
    private SelectorFocus _focus = SelectorFocus.SearchInput;
    private PersonPreview? _preview;
    private string? _error;
    private SelectorRequest? _awaitedRequest;
    private bool _awaitedRequestTaken;
    private int _lastRequestId;
    private SelectorOutcome? _outcome;

    /// <param name="sourceError">Why the selector cannot be used, such as an unsupported game build.</param>
    public PersonSelectorSession(string? sourceError = null)
    {
        if (string.IsNullOrWhiteSpace(sourceError))
        {
            return;
        }

        _mode = SelectorMode.Unavailable;
        _focus = SelectorFocus.CancelAction;
        _error = sourceError;
    }

    public SelectorSnapshot Snapshot => new(
        _mode,
        _searchText,
        _results,
        _focusedIndex,
        _focus,
        _preview,
        Message(),
        _error,
        _excluded,
        IsBusy,
        _truncated);

    public SelectorOutcome? Outcome => _outcome;

    private bool IsBusy =>
        _mode is SelectorMode.Searching or SelectorMode.LoadingPreview or SelectorMode.Confirming;

    /// <summary>Returns the read the session waits for, once; null when there is nothing new to read.</summary>
    public SelectorRequest? TakeRequest()
    {
        if (_awaitedRequest is null || _awaitedRequestTaken)
        {
            return null;
        }

        _awaitedRequestTaken = true;
        return _awaitedRequest;
    }

    public void SetSearchText(string? text)
    {
        if (_outcome is not null || _mode == SelectorMode.Unavailable)
        {
            return;
        }

        _searchText = text ?? string.Empty;
        if (string.Equals(PersonSearchQuery.NormalizeQuery(_searchText), _query, StringComparison.Ordinal))
        {
            // The same search, typed differently: a trailing space starts nothing and changes
            // nothing. A search that failed is asked again by the retry command.
            return;
        }

        _preview = null;
        _focus = SelectorFocus.SearchInput;
        StartSearch();
    }

    public void Execute(SelectorCommand command)
    {
        if (!Enum.IsDefined(command))
        {
            throw new ArgumentOutOfRangeException(nameof(command), command, "Unsupported selector command.");
        }

        if (_outcome is not null)
        {
            return;
        }

        if (command == SelectorCommand.Cancel)
        {
            Close(SelectorOutcome.CreateCancelled());
            return;
        }

        if (IsBusy)
        {
            return;
        }

        if (_mode is not (SelectorMode.SearchFailed or SelectorMode.Unavailable))
        {
            // Elsewhere an error reports the previous input and ends with the next one.
            _error = null;
        }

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
            case SelectorCommand.Confirm:
                Confirm();
                break;
        }
    }

    /// <summary>
    /// Starts the preview of the result at <paramref name="index"/>, as activating that row in the
    /// results list does, wherever the focus is. A row that is not shown is ignored.
    /// </summary>
    public void ActivateResult(int index)
    {
        if (_outcome is not null || _mode != SelectorMode.Results || index < 0 || index >= _results.Count)
        {
            return;
        }

        _error = null;
        _focusedIndex = index;
        _focus = SelectorFocus.ResultsList;
        StartPreview();
    }

    public void CompleteSearch(int requestId, PersonSearchOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        if (Answered<SearchRequest>(requestId) is null)
        {
            return;
        }

        _results = outcome.Results;
        _excluded = outcome.Excluded;
        _truncated = outcome.Truncated;
        if (_results.Count > 0)
        {
            _mode = SelectorMode.Results;
            return;
        }

        // People FM found who could not be read are unknown, not ineligible: with nobody to show,
        // saying that no eligible person matches would pass a failed read off as an empty result.
        var unreadable = _excluded.FirstOrDefault(person => person.Unreadable);
        if (unreadable is null)
        {
            _mode = SelectorMode.NoResults;
            return;
        }

        _mode = SelectorMode.SearchFailed;
        _error = "FM found people for this search, but they could not be read: " + unreadable.Reason;
    }

    public void FailSearch(int requestId, string error)
    {
        if (Answered<SearchRequest>(requestId) is null)
        {
            return;
        }

        _mode = SelectorMode.SearchFailed;
        _error = OrDefault(error, "The people in this career could not be searched.");
    }

    public void CompletePreview(int requestId, PersonRecord person)
    {
        var request = Answered<PreviewRequest>(requestId);
        if (request is null)
        {
            return;
        }

        var eligibility = PersonEligibility.Evaluate(person);
        if (!eligibility.IsEligible)
        {
            ReturnToResults(eligibility.Reason);
            return;
        }

        if (person.Identity.Uid != request.Person.Identity.Uid)
        {
            ReturnToResults("The person that was read is not the selected person.");
            return;
        }

        _preview = PersonPreview.FromRecord(person);
        _mode = SelectorMode.Preview;
        _focus = SelectorFocus.PreviewConfirm;
    }

    public void FailPreview(int requestId, string error)
    {
        if (Answered<PreviewRequest>(requestId) is not null)
        {
            ReturnToResults(OrDefault(error, "The person could not be read."));
        }
    }

    public void CompleteConfirmation(int requestId, PersonRecord live)
    {
        var request = Answered<ConfirmRequest>(requestId);
        if (request is null)
        {
            return;
        }

        var validation = LiveSelectionRevalidator.Revalidate(request.Previewed, live, null);
        if (validation.Succeeded && validation.Person is not null)
        {
            Close(SelectorOutcome.CreateConfirmed(validation.Person));
            return;
        }

        _mode = SelectorMode.Preview;
        _error = validation.Error;
    }

    public void RejectConfirmation(int requestId, string error)
    {
        if (Answered<ConfirmRequest>(requestId) is null)
        {
            return;
        }

        _mode = SelectorMode.Preview;
        _error = OrDefault(error, "The selected person could not be confirmed.");
    }

    private static string OrDefault(string? error, string fallback) =>
        string.IsNullOrWhiteSpace(error) ? fallback : error;

    /// <summary>What the selector says in its mode besides an error; null where the error says everything.</summary>
    private string? Message() => _mode switch
    {
        SelectorMode.Browse => BrowseHint,
        SelectorMode.Searching => "Searching…",
        SelectorMode.NoResults => Sentences(
            _truncated ? NoEligibleAmongFirstMatchesMessage : NoResultsMessage,
            ExcludedPeople()),
        SelectorMode.Results => Sentences(
            _truncated
                ? "Showing the first "
                    + _results.Count.ToString(CultureInfo.InvariantCulture)
                    + " matches. Refine the search to narrow them."
                : null,
            ExcludedPeople()),
        SelectorMode.LoadingPreview => "Reading the selected person…",
        SelectorMode.Preview => "Confirm to fill manager creation from this person.",
        SelectorMode.Confirming => "Checking the selected person…",
        _ => null,
    };

    /// <summary>How many people FM found that are not offered, and each different reason once; null when there are none.</summary>
    private string? ExcludedPeople() =>
        _excluded.Count == 0
            ? null
            : _excluded.Count.ToString(CultureInfo.InvariantCulture)
                + " more matched but cannot be selected: "
                + string.Join("; ", _excluded.Select(person => person.Reason.TrimEnd('.', ' ')).Distinct(StringComparer.Ordinal))
                + ".";

    private static string? Sentences(string? first, string? second) =>
        first is null || second is null ? first ?? second : first + " " + second;

    private void StartSearch()
    {
        _results = Array.Empty<PersonSearchResult>();
        _excluded = Array.Empty<ExcludedPerson>();
        _truncated = false;
        _focusedIndex = 0;
        _error = null;

        var query = PersonSearchQuery.NormalizeQuery(_searchText);
        if (query.Length < PersonSearchQuery.MinimumQueryLength)
        {
            _awaitedRequest = null;
            _query = null;
            _mode = SelectorMode.Browse;
            return;
        }

        _query = query;
        _mode = SelectorMode.Searching;
        Await(new SearchRequest(++_lastRequestId, query));
    }

    private void Await(SelectorRequest request)
    {
        _awaitedRequest = request;
        _awaitedRequestTaken = false;
    }

    /// <summary>Returns the awaited request when <paramref name="requestId"/> answers it, and stops waiting for it.</summary>
    private TRequest? Answered<TRequest>(int requestId)
        where TRequest : SelectorRequest
    {
        if (_outcome is not null || _awaitedRequest is not TRequest request || request.Id != requestId)
        {
            return null;
        }

        _awaitedRequest = null;
        return request;
    }

    private void Close(SelectorOutcome outcome)
    {
        _outcome = outcome;
        _awaitedRequest = null;
    }

    private void ReturnToResults(string? error)
    {
        _preview = null;
        _mode = SelectorMode.Results;
        _focus = SelectorFocus.ResultsList;
        _error = error;
    }

    private void MoveFocus(int delta)
    {
        var order = FocusOrder();
        var current = Array.IndexOf(order, _focus);
        _focus = current < 0 ? order[0] : order[(current + delta + order.Length) % order.Length];
    }

    private SelectorFocus[] FocusOrder() => _mode switch
    {
        SelectorMode.Unavailable => new[] { SelectorFocus.CancelAction },
        SelectorMode.Preview => new[] { SelectorFocus.PreviewConfirm, SelectorFocus.PreviewBack },
        SelectorMode.Results => new[] { SelectorFocus.SearchInput, SelectorFocus.ResultsList, SelectorFocus.CancelAction },
        _ => new[] { SelectorFocus.SearchInput, SelectorFocus.CancelAction },
    };

    private void MoveResult(int delta)
    {
        if (_mode != SelectorMode.Results || _focus == SelectorFocus.CancelAction)
        {
            return;
        }

        _focusedIndex = Math.Clamp(_focusedIndex + delta, 0, _results.Count - 1);
    }

    private void Activate()
    {
        if (_focus == SelectorFocus.CancelAction)
        {
            Close(SelectorOutcome.CreateCancelled());
            return;
        }

        switch (_mode)
        {
            case SelectorMode.Preview when _focus == SelectorFocus.PreviewBack:
                Back();
                break;
            case SelectorMode.Preview:
                Confirm();
                break;
            case SelectorMode.Results:
                StartPreview();
                break;
            case SelectorMode.SearchFailed:
                StartSearch();
                break;
        }
    }

    private void StartPreview()
    {
        _mode = SelectorMode.LoadingPreview;
        Await(new PreviewRequest(++_lastRequestId, _results[_focusedIndex].Person));
    }

    private void Confirm()
    {
        if (_mode != SelectorMode.Preview || _preview is null)
        {
            return;
        }

        _mode = SelectorMode.Confirming;
        Await(new ConfirmRequest(++_lastRequestId, _preview.Person));
    }

    private void Back()
    {
        if (_mode == SelectorMode.Preview)
        {
            ReturnToResults(null);
        }
    }
}
