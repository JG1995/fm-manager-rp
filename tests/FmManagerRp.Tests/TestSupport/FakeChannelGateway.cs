using System;
using System.Collections.Generic;
using FmManagerRp.Adapter.Interop;

namespace FmManagerRp.Tests.TestSupport;

/// <summary>Records the channels a reader opens and closes, in place of the running game.</summary>
internal sealed class FakeChannelGateway : IChannelGateway
{
    private readonly Dictionary<string, uint> _propertyIds = new(StringComparer.Ordinal);

    public List<(ulong Key, FmReference Target, string Property)> Opened { get; } = new();

    public List<ulong> Closed { get; } = new();

    public List<(ulong Key, InteropValue Value)> Written { get; } = new();

    public HashSet<string> UnknownProperties { get; } = new(StringComparer.Ordinal);

    public HashSet<string> FailingProperties { get; } = new(StringComparer.Ordinal);

    public bool FailCloses { get; set; }

    /// <summary>What resolving a property throws, by its name, as when the game cannot list an object's properties.</summary>
    public Dictionary<string, Exception> ResolveFailures { get; } = new(StringComparer.Ordinal);

    /// <summary>What opening a failing property throws, when it is not the fake's own refusal.</summary>
    public Exception? OpenFailure { get; set; }

    /// <summary>Thrown instead of writing, as the game can refuse a value.</summary>
    public Exception? WriteFailure { get; set; }

    public bool TryResolveProperty(FmReference target, string propertyName, out uint propertyId)
    {
        if (ResolveFailures.TryGetValue(propertyName, out var failure))
        {
            throw failure;
        }

        if (UnknownProperties.Contains(propertyName))
        {
            propertyId = 0;
            return false;
        }

        if (!_propertyIds.TryGetValue(propertyName, out propertyId))
        {
            propertyId = (uint)_propertyIds.Count + 1;
            _propertyIds[propertyName] = propertyId;
        }

        return true;
    }

    public void OpenChannel(ulong key, FmReference target, uint propertyId)
    {
        var property = NameOf(propertyId);
        if (FailingProperties.Contains(property))
        {
            throw OpenFailure ?? new InvalidOperationException($"The game refused to open '{property}'.");
        }

        Opened.Add((key, target, property));
    }

    public void CloseChannel(ulong key)
    {
        Closed.Add(key);
        if (FailCloses)
        {
            throw new InvalidOperationException("The game refused to close the channel.");
        }
    }

    public void WriteChannel(ulong key, InteropValue value)
    {
        if (WriteFailure is not null)
        {
            throw WriteFailure;
        }

        Written.Add((key, value));
    }

    private string NameOf(uint propertyId)
    {
        foreach (var pair in _propertyIds)
        {
            if (pair.Value == propertyId)
            {
                return pair.Key;
            }
        }

        throw new InvalidOperationException($"Property {propertyId} was never resolved.");
    }
}
