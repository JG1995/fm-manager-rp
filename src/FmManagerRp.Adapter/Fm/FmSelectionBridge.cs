using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using BepInEx.Logging;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using HarmonyLib;

namespace FmManagerRp.Adapter.Fm;

/// <summary>
/// The live FM27 selection bridge. It opens FM's own channels for the person search, person
/// profiles, and manager persona, hooks the channel-data delivery FM sends to its UI, and sends
/// manager-persona writes through the reference record FM's manager-creation screen binds.
/// </summary>
internal sealed partial class FmSelectionBridge : IDisposable
{
    private const uint ReferenceTypeKey = 825307168; // "110 "
    private const uint GuidKey = 1198877028; // "Guid"
    private const uint HumanManagerKey = 1214805357; // "Hhum"
    private const uint TeamKey = 1416914273; // "Ttea"
    private const uint SearchTypeKey = 1954115685; // "type"
    private const int PersonTable = 1;
    private const int TeamTable = 24;
    private const int PlayerShortlistSearch = 0;
    private const uint AddManagerEvent = 65;
    private const ulong KeyPrefix = 0x464D_5250_0000_0000UL;

    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(120);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(6);
    private static readonly object InstallGate = new();
    private static FmSelectionBridge? s_active;

    private readonly SelectionContract _contract;
    private readonly ManualLogSource _log;
    private readonly FmTypes _types;
    private readonly FmValueConverter _converter;
    private readonly FmPropertyCatalog _searchProperties;
    private readonly FmPropertyCatalog _personProperties;
    private readonly FmPropertyCatalog _managerProperties;
    private readonly Dictionary<string, InteropValue> _searchCache = new(StringComparer.Ordinal);
    private readonly Dictionary<int, Dictionary<string, InteropValue>> _personCache = new();
    private readonly object _gate = new();
    private Harmony? _harmony;
    private int _sessionGuid;
    private int _humanManagerIndex;
    private int _teamIndex;
    private long _channelCounter;
    private ChannelRead? _activeRead;
    private bool _searchLoaded;
    private bool _commitObserved;
    private bool _suppressCommitCapture;
    private bool _disposed;

    private FmSelectionBridge(SelectionContract contract, ManualLogSource log)
    {
        _contract = contract;
        _log = log;
        _types = FmTypes.Resolve();
        _converter = new FmValueConverter(_types);
        _searchProperties = FmPropertyCatalog.ForDescriptor(_types.PersonSearchReferenceType);
        _personProperties = FmPropertyCatalog.ForDescriptor(_types.PersonReferenceType);
        _managerProperties = FmPropertyCatalog.ForDescriptor(_types.ManagerPersonaReferenceType);
    }

    public static FmSelectionBridge? TryCreate(SelectionContract contract, ManualLogSource log)
    {
        lock (InstallGate)
        {
            if (s_active is not null)
            {
                return s_active;
            }

            try
            {
                var bridge = new FmSelectionBridge(contract, log);
                var harmony = new Harmony("fmmanagerrp.existing-person-selection");
                bridge._harmony = harmony;
                var captureData = new HarmonyMethod(typeof(FmSelectionBridge).GetMethod(
                    nameof(CaptureChannelData),
                    BindingFlags.Static | BindingFlags.NonPublic));
                var captureGuid = new HarmonyMethod(typeof(FmSelectionBridge).GetMethod(
                    nameof(CaptureSessionGuid),
                    BindingFlags.Static | BindingFlags.NonPublic));
                harmony.Patch(bridge._types.OnChannelDataChanged, prefix: captureData);
                harmony.Patch(bridge._types.OpenChannel, prefix: captureGuid);
                try
                {
                    var captureEvent = new HarmonyMethod(typeof(FmSelectionBridge).GetMethod(
                        nameof(CaptureEvent),
                        BindingFlags.Static | BindingFlags.NonPublic));
                    harmony.Patch(bridge._types.SendEvent, prefix: captureEvent);
                }
                catch (Exception)
                {
                    // Without the event hook the bridge still commits with its own event.
                }

                Volatile.Write(ref s_active, bridge);
                return bridge;
            }
            catch (Exception exception)
            {
                log.LogWarning($"Existing-person live interop is unavailable: {exception.Message}");
                return null;
            }
        }
    }

    public void Dispose()
    {
        lock (InstallGate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (ReferenceEquals(Volatile.Read(ref s_active), this))
            {
                Volatile.Write(ref s_active, null);
            }
        }

        _harmony?.UnpatchSelf();
        _harmony = null;
    }

    public void InvalidateLiveReads()
    {
        lock (_gate)
        {
            _searchLoaded = false;
            _searchCache.Clear();
            _personCache.Clear();
        }
    }

    public bool HasObservedCommit() => Volatile.Read(ref _commitObserved);

    public void ResetCommitObservation() => Volatile.Write(ref _commitObserved, false);

    public InteropReadResult ReadSearchMember(string member)
    {
        if (!EnsureSearchLoaded())
        {
            return InteropReadResult.Failure("The live new-career person search is unavailable.");
        }

        lock (_gate)
        {
            return _searchCache.TryGetValue(member, out var value)
                ? InteropReadResult.Success(value)
                : InteropReadResult.Failure($"Search member '{member}' is unavailable.");
        }
    }

    public InteropReadResult ReadPersonMember(int uid, string member)
    {
        if (!EnsurePersonLoaded(uid))
        {
            return InteropReadResult.Failure($"Person {uid} is unavailable from FM.");
        }

        lock (_gate)
        {
            if (_personCache.TryGetValue(uid, out var members) && members.TryGetValue(member, out var value))
            {
                return InteropReadResult.Success(value);
            }

            return InteropReadResult.Failure($"Person {uid} member '{member}' is unavailable.");
        }
    }

    private bool EnsureSearchLoaded()
    {
        lock (_gate)
        {
            if (_searchLoaded)
            {
                return true;
            }
        }

        var subsystem = _types.GetSubsystem();
        if (subsystem is null)
        {
            return false;
        }

        var layout = _contract.Layout;
        var reference = BuildSearchReference();
        var targets = new List<(uint Key, string Member)>();
        if (TryPropertyId(_searchProperties, layout.SearchResultsMember, out var listId))
        {
            targets.Add((listId, layout.SearchResultsMember));
        }

        if (TryPropertyId(_searchProperties, layout.SearchCountMember, out var countId))
        {
            targets.Add((countId, layout.SearchCountMember));
        }

        if (targets.Count < 2)
        {
            _log.LogWarning("FM's person-search reference does not expose the captured PersonList members.");
            return false;
        }

        var values = ReadProperties(subsystem, reference, targets);
        lock (_gate)
        {
            _searchCache.Clear();
            if (values.TryGetValue(layout.SearchResultsMember, out var list))
            {
                _searchCache[layout.SearchResultsMember] = list;
            }

            if (values.TryGetValue(layout.SearchCountMember, out var count))
            {
                _searchCache[layout.SearchCountMember] = count;
            }

            _searchLoaded = _searchCache.ContainsKey(layout.SearchResultsMember)
                && _searchCache.ContainsKey(layout.SearchCountMember);
            if (!_searchLoaded)
            {
                _searchCache.Clear();
                return false;
            }
        }

        var uids = ExtractUids(values.TryGetValue(layout.SearchResultsMember, out var listValue) ? listValue : null);
        PrefetchPeople(subsystem, uids);
        return true;
    }

    private bool EnsurePersonLoaded(int uid)
    {
        lock (_gate)
        {
            if (_personCache.ContainsKey(uid))
            {
                return true;
            }
        }

        var subsystem = _types.GetSubsystem();
        if (subsystem is null)
        {
            return false;
        }

        PrefetchPeople(subsystem, new[] { uid });
        lock (_gate)
        {
            return _personCache.ContainsKey(uid);
        }
    }

    private void PrefetchPeople(object subsystem, IReadOnlyList<int> uids)
    {
        if (uids.Count == 0)
        {
            return;
        }

        var layout = _contract.Layout;
        var targets = new List<(uint Key, string Member)>();
        AddPersonTarget(layout.PersonUidMember, targets);
        AddPersonTarget(layout.PersonNameMember, targets);
        AddPersonTarget(layout.PersonSurnameMember, targets);
        AddPersonTarget(layout.PersonInitialSurnameMember, targets);
        AddPersonTarget(layout.PersonHasCommonNameMember, targets);
        AddPersonTarget(layout.PersonHasNicknameMember, targets);
        AddPersonTarget(layout.PersonGenderMember, targets);
        AddPersonTarget(layout.PersonPlayingHistoryMember, targets);
        AddPersonTarget(layout.PersonNonPlayingHistoryMember, targets);
        AddPersonTarget(layout.GeneratedMember, targets);
        AddPersonTarget(layout.NewgenMember, targets);
        AddPersonTarget(layout.HumanManagedMember, targets);
        AddPersonTarget(layout.RetiredMember, targets);
        if (targets.Count == 0)
        {
            return;
        }

        const int chunkPeople = 64;
        for (var start = 0; start < uids.Count; start += chunkPeople)
        {
            var chunk = uids.Skip(start).Take(chunkPeople).ToArray();
            var references = chunk.Select(uid => (uid, BuildPersonReference(uid))).ToArray();
            var values = ReadPropertiesForReferences(subsystem, references, targets);
            lock (_gate)
            {
                foreach (var uid in chunk)
                {
                    if (values.TryGetValue(uid, out var members) && members.Count > 0)
                    {
                        _personCache[uid] = members;
                    }
                }
            }
        }
    }

    private void AddPersonTarget(string member, List<(uint Key, string Member)> targets)
    {
        if (TryPropertyId(_personProperties, member, out var id))
        {
            targets.Add((id, member));
        }
    }

    private static bool TryPropertyId(FmPropertyCatalog catalog, string member, out uint id) =>
        catalog.TryGetId(member, out id);

    private object BuildSearchReference()
    {
        var layout = _contract.Layout;
        var pairs = new List<(uint, int)> { (ReferenceTypeKey, layout.PersonSearchRecordId) };
        var guid = Volatile.Read(ref _sessionGuid);
        if (guid != 0)
        {
            pairs.Add((GuidKey, guid));
        }

        pairs.Add((HumanManagerKey, (PersonTable << 24) | Math.Max(0, Volatile.Read(ref _humanManagerIndex))));
        pairs.Add((TeamKey, (TeamTable << 24) | Math.Max(0, Volatile.Read(ref _teamIndex))));
        pairs.Add((SearchTypeKey, PlayerShortlistSearch));
        return _types.NewPersonSearchReference(pairs);
    }

    private object BuildPersonReference(int uid) =>
        _types.NewPersonReference(BuildPersonPairs(uid));

    private IEnumerable<(uint, int)> BuildPersonPairs(int uid)
    {
        var layout = _contract.Layout;
        var pairs = new List<(uint, int)> { (ReferenceTypeKey, layout.DatabaseRecordId) };
        var guid = Volatile.Read(ref _sessionGuid);
        if (guid != 0)
        {
            pairs.Add((GuidKey, guid));
        }

        pairs.Add((1685218662u, (PersonTable << 24) | uid));
        return pairs;
    }

    private static void CaptureChannelData(object keys, object values)
    {
        var bridge = Volatile.Read(ref s_active);
        if (bridge is null)
        {
            return;
        }

        try
        {
            bridge.CaptureData(keys, values);
        }
        catch (Exception)
        {
            // A malformed delivery is ignored; FM's own handling continues unchanged.
        }
    }

    private static void CaptureEvent(object[] __args)
    {
        var bridge = Volatile.Read(ref s_active);
        if (bridge is null || bridge._disposed || Volatile.Read(ref bridge._suppressCommitCapture)
            || __args is null || __args.Length == 0 || __args[0] is null)
        {
            return;
        }

        try
        {
            var eventId = Convert.ToUInt32(__args[0], System.Globalization.CultureInfo.InvariantCulture);
            if (eventId is 5 or 6 or 65)
            {
                Volatile.Write(ref bridge._commitObserved, true);
            }
        }
        catch (Exception)
        {
            // Not an interop event number; ignore.
        }
    }

    private static void CaptureSessionGuid(object[] __args)
    {
        var bridge = Volatile.Read(ref s_active);
        if (bridge is null || bridge._disposed || __args is null || __args.Length == 0 || __args[0] is null)
        {
            return;
        }

        try
        {
            // Harmony binds by parameter name; capture the first OpenChannel argument as the reference.
            bridge.ObserveSessionReference(__args[0]);
        }
        catch (Exception)
        {
            // The session Guid is optional; FM accepts references without it.
        }
    }

    private void ObserveSessionReference(object reference)
    {
        if (_types.TryReadGuid(reference, out var guid) && guid != 0)
        {
            var previous = Volatile.Read(ref _sessionGuid);
            if (previous != guid)
            {
                InvalidateLiveReads();
                ResetCommitObservation();
                if (previous != 0)
                {
                    Volatile.Write(ref _humanManagerIndex, 0);
                    Volatile.Write(ref _teamIndex, 0);
                }

                Volatile.Write(ref _sessionGuid, guid);
            }
        }

        if (_types.TryReadPair(reference, out _, out var human, HumanManagerKey) && human != 0)
        {
            Volatile.Write(ref _humanManagerIndex, human & 0x00FF_FFFF);
        }

        if (_types.TryReadPair(reference, out _, out var team, TeamKey) && team != 0)
        {
            Volatile.Write(ref _teamIndex, team & 0x00FF_FFFF);
        }
    }
}
