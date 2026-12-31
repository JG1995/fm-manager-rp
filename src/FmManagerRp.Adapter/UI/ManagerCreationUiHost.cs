using System;
using System.Collections.Generic;
using System.Linq;
using FmManagerRp.Adapter.Fm;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Adapter.UI;

/// <summary>
/// Keeps the "Use Existing Person" action inside the Name step of FM's manager creation, opens the
/// selector from it, and applies a confirmed selection. FM rebuilds the step whenever the user
/// moves between steps, so the host looks a few times a second and puts the action back; it never
/// attaches anywhere else. Main thread only; the apply itself runs on the worker.
/// </summary>
internal sealed class ManagerCreationUiHost : IDisposable
{
    public const string ActionRowName = "fmrp-existing-person-action";

    // The Name step's own elements: the action goes right after the step's heading.
    private const string StepContent = "Content";
    private const string StepHeader = "Header";

    private static readonly TimeSpan LookInterval = TimeSpan.FromMilliseconds(250);

    private readonly IFmUi _ui;
    private readonly IPersonProfilePort _profiles;
    private readonly Func<IPersonSearchPort> _openSearch;
    private readonly ExistingPersonIdentityCreation _creation;
    private readonly ICompatibilityGuard _compatibility;
    private readonly IBackgroundRunner _worker;
    private readonly IMainThreadDispatcher _dispatcher;
    private readonly Func<TimeSpan> _clock;
    private TimeSpan? _lastLook;
    private object? _row;
    private object? _statusText;
    private string _status = string.Empty;
    private string? _lookFailure;
    private ExistingPersonSelectorController? _selector;
    private NativeExistingPersonSelectorView? _selectorView;
    private volatile bool _disposed;

    /// <param name="openSearch">Opens the person search of one selector; the selector disposes it when it closes.</param>
    /// <param name="worker">The worker every identity operation runs on, one at a time.</param>
    public ManagerCreationUiHost(
        IFmUi ui,
        IPersonProfilePort profiles,
        Func<IPersonSearchPort> openSearch,
        ExistingPersonIdentityCreation creation,
        ICompatibilityGuard compatibility,
        IBackgroundRunner worker,
        IMainThreadDispatcher dispatcher,
        Func<TimeSpan> clock)
    {
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _openSearch = openSearch ?? throw new ArgumentNullException(nameof(openSearch));
        _creation = creation ?? throw new ArgumentNullException(nameof(creation));
        _compatibility = compatibility ?? throw new ArgumentNullException(nameof(compatibility));
        _worker = worker ?? throw new ArgumentNullException(nameof(worker));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <summary>Raised on the main thread for every status that says something, so it can be logged as well.</summary>
    public event Action<string>? StatusShown;

    /// <summary>Called every game tick; looks at the screen about four times a second.</summary>
    public void Tick()
    {
        var now = _clock();
        if (_disposed || (_lastLook is { } last && now - last < LookInterval))
        {
            return;
        }

        _lastLook = now;
        try
        {
            if (_selector is not null && _selectorView is { IsOnScreen: false })
            {
                // FM took the dialog down with its layer. The selector it showed is over, and the
                // next click must be able to open another.
                _selector.Execute(SelectorCommand.Cancel);
            }

            if (FindNameStepContent() is { } content && _ui.Find(content, ActionRowName) is null)
            {
                Attach(content);
            }

            _lookFailure = null;
        }
        catch (Exception exception)
        {
            // The tick also drives the rest of the plugin, so a look that fails is said once and tried again.
            var failure = "The existing-person action could not be added to manager creation: " + GameFailure.Reason(exception);
            if (failure != _lookFailure)
            {
                _lookFailure = failure;
                StatusShown?.Invoke(failure);
            }
        }
    }

    /// <summary>Shows what became of the selection or of the identity operation, next to the action.</summary>
    public void ShowStatus(string status)
    {
        if (_disposed)
        {
            return;
        }

        // Told before it is written: the line may be gone with its step, and the telling is what is logged.
        _status = status ?? string.Empty;
        if (_status.Length > 0)
        {
            StatusShown?.Invoke(_status);
        }

        if (_statusText is not null)
        {
            _ui.SetText(_statusText, _status);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _selector?.Execute(SelectorCommand.Cancel);
        if (_row is not null)
        {
            _ui.Remove(_row);
        }
    }

    private object? FindNameStepContent()
    {
        var root = ManagerCreationScreen.FindNameStepDocument(_ui);
        var element = root is null ? null : _ui.Find(root, ManagerCreationScreen.NameStepAnchor);
        while (element is not null && _ui.Name(element) != StepContent)
        {
            element = _ui.Parent(element);
        }

        return element;
    }

    private void Attach(object content)
    {
        _row = _ui.Styled(_ui.CreateElement(), FmClasses.Row, FmClasses.CentredItems, FmClasses.StepBlockGap);
        _ui.SetName(_row, ActionRowName);
        _ui.Add(
            _row,
            _ui.Styled(
                _ui.CreateButton("Use Existing Person", FmClasses.SecondaryButton, OpenSelector),
                FmClasses.GapAfter));
        _statusText = _ui.Styled(_ui.CreateText(_status), FmClasses.Body, FmClasses.SecondaryText);
        _ui.Add(_row, _statusText);

        // Without a heading among the step's children the action goes first.
        var header = _ui.Find(content, StepHeader);
        _ui.Insert(content, header is null ? 0 : _ui.IndexOf(content, header) + 1, _row);
    }

    private void OpenSelector()
    {
        // The dialog goes on the modal layer of the document the step is in.
        if (_disposed || _selector is not null || ManagerCreationScreen.FindNameStepDocument(_ui) is not { } root)
        {
            return;
        }

        var view = new NativeExistingPersonSelectorView(_ui, root);
        try
        {
            // An unsupported game gets a selector that only says why; nothing is read from it.
            var unsupported = _compatibility.Check();
            _selector = new ExistingPersonSelectorController(
                new PersonSelectorSession(unsupported),
                view,
                unsupported is null ? _openSearch() : new NoSearch(unsupported),
                _profiles,
                _worker,
                _dispatcher,
                OnSelectorClosed);
            _selectorView = view;
            view.Bind(_selector);
            _selector.Open();
        }
        catch (Exception exception)
        {
            // A selector that could not be drawn must not stay "open" and block the next attempt,
            // whatever closing it runs into.
            var broken = _selector;
            _selector = null;
            _selectorView = null;
            try
            {
                broken?.Execute(SelectorCommand.Cancel);
                view.Close();
            }
            catch (Exception)
            {
                // What could not be drawn may not let itself be removed either.
            }

            ShowStatus("The existing-person selector could not be opened: " + GameFailure.Reason(exception));
        }
    }

    private void OnSelectorClosed(ExistingPersonSelectionResult selection)
    {
        _selector = null;
        _selectorView = null;
        if (!selection.Confirmed || selection.SelectedPerson is null)
        {
            ShowStatus(string.Empty);
            return;
        }

        // The apply is handed over before anything is shown: the selection the user confirmed must
        // not depend on a status line that can be written.
        var name = selection.SelectedPerson.Identity.Name;
        _worker.Run(() =>
        {
            if (_disposed)
            {
                return;
            }

            string status;
            try
            {
                status = Describe(_creation.Apply(selection), name);
            }
            catch (Exception exception)
            {
                status = "The selection could not be applied: " + GameFailure.Reason(exception);
            }

            _dispatcher.Post(() => ShowStatus(status));
        });
        ShowStatus("Applying " + name + "…");
    }

    private static string Describe(SelectionApplyOutcome outcome, string name)
    {
        if (!outcome.Succeeded)
        {
            return outcome.Error ?? "The selection could not be applied.";
        }

        return outcome.UnfilledFields.Count == 0
            ? $"Filled from {name}. Review the fields and continue as usual."
            : $"Filled from {name}. Pick {Listed(outcome.UnfilledFields)} yourself, review the rest, and continue as usual.";
    }

    private static string Listed(IReadOnlyList<string> items) =>
        items.Count == 1
            ? items[0]
            : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];

    /// <summary>The search of a selector that cannot be used.</summary>
    private sealed class NoSearch : IPersonSearchPort
    {
        private readonly string _reason;

        public NoSearch(string reason)
        {
            _reason = reason;
        }

        public PersonSearchRead Search(string query) => PersonSearchRead.Failed(_reason);
    }
}
