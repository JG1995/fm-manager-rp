using System;
using System.Collections.Generic;
using System.Reflection;
using FmManagerRp.Adapter.Interop;

namespace FmManagerRp.Adapter.Fm;

/// <summary>
/// The calls the adapter makes into FM's interop subsystem, each as FM's own UI makes it. Every
/// method runs on the game's main thread; the interop host calls them from the subsystem's tick.
/// </summary>
internal sealed class FmGateway : IChannelGateway
{
    // Data slots are numbered. FM's UI used about 9,600 in a long session and ValueScout's bridge
    // takes 50,000 to 59,999, so the plugin's own start above both, with version 1.
    private const int FirstDataSlot = 60_000;
    private const int DataSlotCount = 30_000;
    private const ulong DataSlotVersion = 1UL << 32;

    private readonly FmInteropTypes _types;
    private readonly FmValueConverter _converter;
    private readonly Dictionary<string, Dictionary<string, uint>> _propertiesByType = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyCollection<string>> _declaredPropertiesByType = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ReferenceSource> _referenceSources = new(StringComparer.Ordinal);
    private readonly Dictionary<ulong, int> _slotByKey = new();
    private readonly HashSet<int> _slotsInUse = new();
    private int _nextSlot;

    public FmGateway(FmInteropTypes types, FmValueConverter converter)
    {
        _types = types ?? throw new ArgumentNullException(nameof(types));
        _converter = converter ?? throw new ArgumentNullException(nameof(converter));
    }

    /// <summary>FM's interop subsystem, taken from the hook on its tick. Null until the game ticks.</summary>
    public object? Subsystem { get; set; }

    /// <summary>The running game's own reference, or null when no game is open.</summary>
    public FmReference? TryDescribeGame()
    {
        var game = _types.GameReferenceInstance.Invoke(null, null);
        return game is null ? null : _converter.DescribeReference(game);
    }

    public bool TryResolveProperty(FmReference target, string propertyName, out uint propertyId)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!_propertiesByType.TryGetValue(target.TypeName, out var properties))
        {
            properties = ListProperties(target);

            // An object that lists nothing was probably asked too early; the next read asks again.
            if (properties.Count > 0)
            {
                _propertiesByType[target.TypeName] = properties;
            }
        }

        return properties.TryGetValue(propertyName, out propertyId);
    }

    public void OpenChannel(ulong key, FmReference target, uint propertyId)
    {
        var subsystem = RequireSubsystem();
        var reference = CreateReference(target);
        var property = _types.PropertyIdConstructor.Invoke(new object[] { propertyId });
        var nodeKey = Key(key);
        var slot = TakeSlot(key);

        // FM sends no data on a channel whose key it has no node for, and FM's UI gives every node
        // a data slot. This is the order FM's own handler uses.
        _types.AddNode.Invoke(subsystem, new[] { nodeKey, _types.RootKey.Invoke(null, null)!, property });
        _types.AddData.Invoke(subsystem, new[] { slot });
        _types.SetTarget.Invoke(subsystem, new[] { nodeKey, slot });
        _types.OpenChannel.Invoke(subsystem, new[] { reference, property, nodeKey });
    }

    public void CloseChannel(ulong key)
    {
        var subsystem = RequireSubsystem();
        var nodeKey = Key(key);
        Exception? failure = null;
        Attempt(() => _types.CloseChannel.Invoke(subsystem, new[] { nodeKey }), ref failure);
        if (_slotByKey.Remove(key, out var slotIndex))
        {
            _slotsInUse.Remove(slotIndex);
            Attempt(() => _types.ReleaseData.Invoke(subsystem, new[] { DataSlot(slotIndex) }), ref failure);
        }

        Attempt(() => _types.RemoveNode.Invoke(subsystem, new[] { nodeKey }), ref failure);
        if (failure is not null)
        {
            throw failure;
        }
    }

    public void WriteChannel(ulong key, InteropValue value)
    {
        if (!_slotByKey.TryGetValue(key, out var slotIndex))
        {
            throw new InvalidOperationException("The channel is not open.");
        }

        // FM's bound controls set the node's data and then tell the channel it changed.
        var subsystem = RequireSubsystem();
        var typedValue = CreateValue(value);
        _types.SetData.Invoke(subsystem, new[] { DataSlot(slotIndex), typedValue });
        _types.UpdateChannelData.Invoke(subsystem, new[] { Key(key), typedValue });
    }

    /// <summary>Sends one of FM's own events to a game object, with no data, as FM's UI does.</summary>
    public void SendEvent(uint eventId, FmReference target) =>
        _types.SendEvent.Invoke(RequireSubsystem(), new object?[] { eventId, CreateReference(target), null });

    /// <summary>One of FM's typed values holding a plain value.</summary>
    public object CreateValue(InteropValue value) =>
        value switch
        {
            InteropStringValue text => _types.CreateString.Invoke(null, new object[] { text.Value })!,
            InteropBooleanValue boolean => _types.CreateBoolean.Invoke(null, new object[] { boolean.Value })!,
            InteropIntegerValue { Value: >= int.MinValue and <= int.MaxValue } integer =>
                _types.CreateInt.Invoke(null, new object[] { (int)integer.Value })!,
            InteropIntegerValue integer => _types.CreateLong.Invoke(null, new object[] { integer.Value })!,
            InteropNullValue => _types.TypedNull.Invoke(null, null)!,
            _ => throw new InvalidOperationException($"FM cannot be sent a {value.GetType().Name}."),
        };

    public object CreateReference(FmReference reference)
    {
        if (!_referenceSources.TryGetValue(reference.TypeName, out var source))
        {
            var type = FmAssemblies.TryFindByName(reference.TypeName)
                ?? throw new InvalidOperationException($"FM has no reference class '{reference.TypeName}' in this game build.");
            source = FindReferenceSource(type, _types.PairList)
                ?? throw new InvalidOperationException(
                    $"'{reference.TypeName}' can neither be built from pairs nor taken from an Instance of its own in this game build.");
            _referenceSources[reference.TypeName] = source;
        }

        if (source.FromPairs is not { } constructor)
        {
            // A class FM keeps one object of, such as the game itself: that object is the reference.
            return source.Instance!.Invoke(null, null)
                ?? throw new InvalidOperationException($"FM holds no '{reference.TypeName}' at the moment.");
        }

        var pairs = Activator.CreateInstance(_types.PairList)!;
        foreach (var item in reference.Pairs)
        {
            var pair = Activator.CreateInstance(_types.Pair)!;
            _types.PairId.SetValue(pair, item.Key);
            _types.PairValue.SetValue(pair, item.Value);
            _types.PairListAdd.Invoke(pairs, new[] { pair });
        }

        return constructor.Invoke(new[] { pairs });
    }

    /// <summary>
    /// How an object of a reference class is obtained: built from the pairs that name it where the
    /// class has that constructor, otherwise FM's own single object of the class, its static
    /// <c>Instance</c>. Null when the class offers neither. Resolving it calls nothing in the game.
    /// </summary>
    public static ReferenceSource? FindReferenceSource(Type referenceType, Type pairList)
    {
        ArgumentNullException.ThrowIfNull(referenceType);
        ArgumentNullException.ThrowIfNull(pairList);
        if (referenceType.GetConstructor(new[] { pairList }) is { } fromPairs)
        {
            return new ReferenceSource(fromPairs, null);
        }

        var instance = referenceType
            .GetProperty("Instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)?
            .GetGetMethod();
        return instance is not null && instance.ReturnType == referenceType
            ? new ReferenceSource(null, instance)
            : null;
    }

    /// <summary>
    /// The names of the properties a reference class declares in its own static table. Empty when
    /// the class is not in this game build or lists nothing yet. The compatibility probe asks this
    /// before any object of the class exists.
    /// </summary>
    public IReadOnlyCollection<string> ListDeclaredProperties(string referenceTypeName)
    {
        ArgumentNullException.ThrowIfNull(referenceTypeName);
        if (_declaredPropertiesByType.TryGetValue(referenceTypeName, out var cached))
        {
            return cached;
        }

        var table = FmAssemblies.TryFindByName(referenceTypeName) is { } type
            ? FindDeclaredPropertyTable(type, _types.PropertyIdList)
            : null;
        if (table is null)
        {
            return Array.Empty<string>();
        }

        var listed = Activator.CreateInstance(_types.PropertyIdList)!;
        table.Invoke(null, new[] { listed });
        var names = ReadPropertyList(listed).Keys;

        // As with an object's own list, an empty answer may only mean the game was asked too early.
        if (names.Count > 0)
        {
            _declaredPropertiesByType[referenceTypeName] = names;
        }

        return names;
    }

    /// <summary>
    /// A reference class's own <c>GetPropertiesInternal(List&lt;PropertyID&gt;)</c>, which fills in its
    /// static property table. Resolving it calls nothing in the game.
    /// </summary>
    public static MethodInfo? FindDeclaredPropertyTable(Type referenceType, Type propertyIdList)
    {
        ArgumentNullException.ThrowIfNull(referenceType);
        ArgumentNullException.ThrowIfNull(propertyIdList);
        return referenceType.GetMethod(
            "GetPropertiesInternal",
            BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly,
            null,
            new[] { propertyIdList },
            null);
    }

    private Dictionary<string, uint> ListProperties(FmReference target)
    {
        // An object lists its own properties, each printed as Name:number. The numbers cannot be
        // derived from the names, and the instance lists some the class's static table lacks.
        var listed = Activator.CreateInstance(_types.PropertyIdList)!;
        _types.ReferenceGetProperties.Invoke(CreateReference(target), new[] { listed });
        return ReadPropertyList(listed);
    }

    private Dictionary<string, uint> ReadPropertyList(object listed)
    {
        var count = (int)_types.PropertyIdListCount.Invoke(listed, null)!;
        var properties = new Dictionary<string, uint>(count, StringComparer.Ordinal);
        for (var index = 0; index < count; index++)
        {
            var property = _types.PropertyIdListItem.Invoke(listed, new object[] { index })!;
            var name = FmValueConverter.PropertyName(_types.PropertyIdToString.Invoke(property, null) as string);
            if (!string.IsNullOrEmpty(name))
            {
                properties[name] = (uint)_types.PropertyIdValue.GetValue(property)!;
            }
        }

        return properties;
    }

    private object RequireSubsystem() =>
        Subsystem ?? throw new InvalidOperationException("FM's interop subsystem has not ticked yet.");

    private object Key(ulong key) => _types.KeyConstructor.Invoke(new object[] { key });

    private object TakeSlot(ulong key)
    {
        for (var tried = 0; tried < DataSlotCount; tried++)
        {
            var index = FirstDataSlot + _nextSlot;
            _nextSlot = (_nextSlot + 1) % DataSlotCount;
            if (_slotsInUse.Add(index))
            {
                _slotByKey[key] = index;
                return DataSlot(index);
            }
        }

        throw new InvalidOperationException("Too many channels are open at once.");
    }

    private object DataSlot(int index)
    {
        var slot = Activator.CreateInstance(_types.DataKey)!;
        _types.DataKeyValue.SetValue(slot, DataSlotVersion | (uint)index);
        return slot;
    }

    private static void Attempt(Action release, ref Exception? failure)
    {
        try
        {
            release();
        }
        catch (Exception exception)
        {
            failure ??= exception.InnerException ?? exception;
        }
    }
}

/// <summary>Where an object of one of FM's reference classes comes from: exactly one of the two is set.</summary>
/// <param name="FromPairs">The constructor that takes the pairs naming the object.</param>
/// <param name="Instance">The static getter of FM's own single object of the class.</param>
internal sealed record ReferenceSource(ConstructorInfo? FromPairs, MethodInfo? Instance);
