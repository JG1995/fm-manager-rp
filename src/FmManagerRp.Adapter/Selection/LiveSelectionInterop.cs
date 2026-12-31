using System;
using BepInEx.Logging;
using FmManagerRp.Adapter.Fm;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Threading;

namespace FmManagerRp.Adapter.Selection;

/// <summary>The live operations a selection interop port provides; the real one is <see cref="FmSelectionBridge"/>.</summary>
internal interface IFmSelectionPort
{
    InteropReadResult ReadSearchMember(string member);

    InteropReadResult ReadPersonMember(int uid, string member);

    InteropReadResult ReadManagerPersonaMember(string member);

    InteropReadResult ReadCreatedManagerUid();

    InteropActionResult WriteManagerPersonaMember(string member, InteropValue value);

    InteropCommitResult CommitManagerCreation();

    void InvalidateLiveReads();

    bool HasObservedCommit();

    void ResetCommitObservation();
}

/// <summary>
/// The production <see cref="ISelectionInterop"/>: every call is marshalled through the adapter's
/// main-thread dispatcher to <see cref="FmSelectionBridge"/>. If the bridge cannot resolve the live
/// FM27 interop members, every operation fails closed with a visible error instead of guessing.
/// </summary>
public sealed class LiveSelectionInterop : ISelectionInterop, IDisposable
{
    private readonly SelectionContract _contract;
    private readonly IMainThreadDispatcher _dispatcher;
    private readonly ManualLogSource _log;
    private readonly Func<IFmSelectionPort?> _portFactory;
    private readonly object _gate = new();
    private IFmSelectionPort? _port;
    private bool _disposed;

    public LiveSelectionInterop(SelectionContract contract, IMainThreadDispatcher dispatcher)
        : this(contract, dispatcher, Logger.CreateLogSource("FmManagerRp.Selection"), null)
    {
    }

    public LiveSelectionInterop(
        SelectionContract contract,
        IMainThreadDispatcher dispatcher,
        ManualLogSource log)
        : this(contract, dispatcher, log, null)
    {
    }

    internal LiveSelectionInterop(
        SelectionContract contract,
        IMainThreadDispatcher dispatcher,
        ManualLogSource log,
        Func<IFmSelectionPort?>? portFactory)
    {
        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _portFactory = portFactory ?? (() => FmSelectionBridge.TryCreate(_contract, _log));
    }

    public InteropReadResult ReadSearchMember(string member) =>
        RunRead(port => port.ReadSearchMember(member), "search");

    public InteropReadResult ReadPersonMember(int uid, string member) =>
        RunRead(port => port.ReadPersonMember(uid, member), "person profile");

    public InteropReadResult ReadManagerPersonaMember(string member) =>
        RunRead(port => port.ReadManagerPersonaMember(member), "manager persona");

    public InteropReadResult ReadCreatedManagerUid() =>
        RunRead(port => port.ReadCreatedManagerUid(), "created manager UID");

    public InteropActionResult WriteManagerPersonaMember(string member, InteropValue value) =>
        RunAction(port => port.WriteManagerPersonaMember(member, value), "manager persona write");

    public InteropCommitResult CommitManagerCreation() =>
        RunCommit(port => port.CommitManagerCreation(), "manager creation commit");

    public void InvalidateLiveReads() =>
        RunSignal(port => port.InvalidateLiveReads(), "invalidate live reads");

    public bool HasObservedCommit() => RunQuery(port => port.HasObservedCommit(), "observed commit");

    public void ResetCommitObservation() =>
        RunSignal(port => port.ResetCommitObservation(), "reset commit observation");

    public void Initialize()
    {
        try
        {
            _dispatcher.Invoke(() =>
            {
                ResolvePort();
                return true;
            });
        }
        catch (Exception exception)
        {
            _log.LogWarning($"The live FM selection bridge could not be initialized: {exception.Message}");
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_port is IDisposable disposable)
            {
                disposable.Dispose();
            }

            _port = null;
        }
    }

    private InteropReadResult RunRead(Func<IFmSelectionPort, InteropReadResult> call, string operation)
    {
        try
        {
            return _dispatcher.Invoke(() =>
            {
                var port = ResolvePort();
                return port is null
                    ? InteropReadResult.Failure(
                        $"The live FM interop for the {operation} is unavailable in this game build or screen.")
                    : call(port);
            });
        }
        catch (Exception exception)
        {
            return InteropReadResult.Failure($"The live FM interop for the {operation} failed: {exception.Message}");
        }
    }

    private InteropActionResult RunAction(Func<IFmSelectionPort, InteropActionResult> call, string operation)
    {
        try
        {
            return _dispatcher.Invoke(() =>
            {
                var port = ResolvePort();
                return port is null
                    ? InteropActionResult.Failure(
                        $"The live FM interop for the {operation} is unavailable in this game build or screen.")
                    : call(port);
            });
        }
        catch (Exception exception)
        {
            return InteropActionResult.Failure($"The live FM interop for the {operation} failed: {exception.Message}");
        }
    }

    private InteropCommitResult RunCommit(Func<IFmSelectionPort, InteropCommitResult> call, string operation)
    {
        try
        {
            return _dispatcher.Invoke(() =>
            {
                var port = ResolvePort();
                return port is null
                    ? InteropCommitResult.Rejected(
                        $"The live FM interop for the {operation} is unavailable in this game build or screen.")
                    : call(port);
            });
        }
        catch (Exception exception)
        {
            return InteropCommitResult.Rejected($"The live FM interop for the {operation} failed: {exception.Message}");
        }
    }

    private void RunSignal(Action<IFmSelectionPort> call, string operation)
    {
        try
        {
            _dispatcher.Invoke(() =>
            {
                var port = ResolvePort();
                if (port is null)
                {
                    return true;
                }

                call(port);
                return true;
            });
        }
        catch (Exception exception)
        {
            _log.LogWarning($"The live FM interop could not {operation}: {exception.Message}");
        }
    }

    private bool RunQuery(Func<IFmSelectionPort, bool> call, string operation)
    {
        try
        {
            return _dispatcher.Invoke(() =>
            {
                var port = ResolvePort();
                return port is not null && call(port);
            });
        }
        catch (Exception exception)
        {
            _log.LogWarning($"The live FM interop could not read {operation}: {exception.Message}");
            return false;
        }
    }

    private IFmSelectionPort? ResolvePort()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return null;
            }

            if (_port is not null)
            {
                return _port;
            }

            _port = _portFactory();
            return _port;
        }
    }
}
