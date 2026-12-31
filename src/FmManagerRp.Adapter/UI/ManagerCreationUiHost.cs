using System;
using System.Globalization;
using System.Threading;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Adapter.UI;

/// <summary>
/// Keeps the "Use Existing Person" action inside the Name step of FM's manager creation, opens the
/// selector from it, and hands a confirmed selection on to be applied. FM rebuilds the step
/// whenever the user moves between steps, so the host looks a few times a second and puts the
/// action back; it never attaches anywhere else. A status is shown next to the action, or as a
/// notice on FM's modal layer once the step is gone. Main thread only.
/// </summary>
internal sealed class ManagerCreationUiHost : IDisposable
{
    public const string ActionRowName = "fmrp-existing-person-action";

    private static readonly TimeSpan LookInterval = TimeSpan.FromMilliseconds(250);

    private readonly IFmUi _ui;
    private readonly IPersonProfilePort _profiles;
    private readonly Func<IPersonSearchPort> _openSearch;
    private readonly Action<ExistingPersonSelectionResult, Action<SelectionApplyOutcome>> _apply;
    private readonly ICompatibilityGuard _compatibility;
    private readonly IBackgroundRunner _worker;
    private readonly IMainThreadDispatcher _dispatcher;
    private readonly Func<TimeSpan> _clock;
    private readonly StatusNotice _notice;
    private TimeSpan? _lastLook;
    private object? _stepDocument;
    private object? _row;
    private object? _statusText;
    private string _status = string.Empty;
    private string? _lookFailure;

    // A selector that was opened and is still to be measured and told: where it was put, and when.
    private (bool OnModalLayer, TimeSpan At)? _opened;
    private ExistingPersonSelectorController? _selector;
    private NativeExistingPersonSelectorView? _selectorView;
    private bool _disposed;

    /// <param name="openSearch">Opens the person search of one selector; the selector disposes it when it closes.</param>
    /// <param name="apply">
    /// Takes a confirmed selection to be applied, and what to tell once that is done. The outcome
    /// is told later, on the main thread.
    /// </param>
    /// <param name="worker">The worker a selector's reads run on.</param>
    public ManagerCreationUiHost(
        IFmUi ui,
        IPersonProfilePort profiles,
        Func<IPersonSearchPort> openSearch,
        Action<ExistingPersonSelectionResult, Action<SelectionApplyOutcome>> apply,
        ICompatibilityGuard compatibility,
        IBackgroundRunner worker,
        IMainThreadDispatcher dispatcher,
        Func<TimeSpan> clock)
    {
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _openSearch = openSearch ?? throw new ArgumentNullException(nameof(openSearch));
        _apply = apply ?? throw new ArgumentNullException(nameof(apply));
        _compatibility = compatibility ?? throw new ArgumentNullException(nameof(compatibility));
        _worker = worker ?? throw new ArgumentNullException(nameof(worker));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _notice = new StatusNotice(_ui);
    }

    /// <summary>Raised on the main thread for every status that says something, so it can be logged as well.</summary>
    public event Action<string>? StatusShown;

    /// <summary>
    /// Raised once for every selector that was opened, at the look after FM has laid it out: where
    /// it was put and how large it is on screen. For the log; a dialog that covers nothing is one
    /// nobody sees.
    /// </summary>
    public event Action<string>? SelectorOpened;

    /// <summary>Called every game tick; looks at the screen about four times a second.</summary>
    public void Tick()
    {
        var now = _clock();
        if (_disposed || (_lastLook is { } last && now - last < LookInterval))
        {
            return;
        }

        _lastLook = now;
        if (_opened is { } opened && now - opened.At >= LookInterval)
        {
            _opened = null;
            TellOpened(opened.OnModalLayer);
        }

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

    /// <summary>
    /// Shows what became of the selection or of the identity operation: next to the action while
    /// that is on screen, and otherwise as a notice, because an outcome that arrives after manager
    /// creation was left has no status line to appear in.
    /// </summary>
    public void ShowStatus(string status)
    {
        if (_disposed)
        {
            return;
        }

        // Told before it is drawn: drawing can fail, and the telling is what is logged.
        _status = status ?? string.Empty;
        if (_status.Length > 0)
        {
            StatusShown?.Invoke(_status);
        }

        if (_row is not null && _statusText is not null && _ui.IsAttached(_row))
        {
            _ui.SetText(_statusText, _status);
        }
        else if (_status.Length > 0)
        {
            _notice.Show(_status, FindNoticeLayer);
        }
    }

    /// <summary>
    /// Forgets the status of the career that was being created, so the next manager creation does
    /// not open with its outcome. Called when FM creates or loads another game, inside FM's own
    /// send, so it only takes note.
    /// </summary>
    public void ForgetStatus() => _status = string.Empty;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _selector?.Execute(SelectorCommand.Cancel);
        _notice.Close();
        if (_row is not null)
        {
            _ui.Remove(_row);
        }
    }

    private object? FindNameStepContent()
    {
        if (_ui.FindNameStepDocument() is not { } root)
        {
            return null;
        }

        _stepDocument = root;
        var element = _ui.Find(root, SelectionContract.ManagerCreation.FirstNameTemplate);
        while (element is not null && _ui.Name(element) != SelectionContract.ManagerCreation.StepContent)
        {
            element = _ui.Parent(element);
        }

        return element;
    }

    /// <summary>
    /// The modal layer a notice goes on: that of the document that last showed the name step, where
    /// the selector was shown too, and otherwise the first one any of FM's documents has.
    /// </summary>
    private object? FindNoticeLayer()
    {
        if (_stepDocument is { } known && _ui.IsAttached(known) && _ui.FindModalLayer(known) is { } own)
        {
            return own;
        }

        foreach (var root in _ui.FindDocumentRoots())
        {
            if (_ui.FindModalLayer(root) is { } layer)
            {
                return layer;
            }
        }

        return null;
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

        // The action goes right after the step's heading; without one among the step's children it goes first.
        var header = _ui.Find(content, SelectionContract.ManagerCreation.StepHeader);
        _ui.Insert(content, header is null ? 0 : _ui.IndexOf(content, header) + 1, _row);
    }

    private void OpenSelector()
    {
        // The dialog goes on the modal layer of the document the step is in.
        if (_disposed || _selector is not null || _ui.FindNameStepDocument() is not { } root)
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
            return;
        }

        _opened = (_ui.FindModalLayer(root) is not null, _clock());
    }

    /// <summary>Tells where the selector was put and what it covers on screen. Never fails the tick.</summary>
    private void TellOpened(bool onModalLayer)
    {
        var opened = "The existing-person selector was opened "
            + (onModalLayer ? "on FM's modal layer" : "on the document itself, which has no modal layer");
        var and = onModalLayer ? " and " : ", and ";
        string told;
        if (_selectorView is not { } view)
        {
            told = opened + and + "closed before it was measured.";
        }
        else
        {
            try
            {
                var (width, height) = view.SizeOnScreen;
                told = opened + and + "covers "
                    + width.ToString("0", CultureInfo.InvariantCulture) + "×"
                    + height.ToString("0", CultureInfo.InvariantCulture) + " pixels"
                    + (width < 1 || height < 1 ? ": it is not visible." : ".");
            }
            catch (Exception exception)
            {
                told = opened + "; its size could not be read: " + GameFailure.Reason(exception);
            }
        }

        try
        {
            SelectorOpened?.Invoke(told);
        }
        catch (Exception)
        {
            // What is told here is for the log only; a listener that fails must not stop the tick.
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
        _apply(selection, outcome => ShowStatus(outcome.Describe(name)));
        ShowStatus("Applying " + name + "…");
    }

    /// <summary>The search of a selector that cannot be used.</summary>
    private sealed class NoSearch : IPersonSearchPort
    {
        private readonly string _reason;

        public NoSearch(string reason)
        {
            _reason = reason;
        }

        public PersonSearchRead Search(string query, CancellationToken cancellation) => PersonSearchRead.Failed(_reason);
    }
}
