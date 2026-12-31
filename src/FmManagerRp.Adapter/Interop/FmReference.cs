using System;
using System.Collections.Generic;
using System.Linq;

namespace FmManagerRp.Adapter.Interop;

/// <summary>One pair of an FM reference: a four-character key, as a number, and its value.</summary>
public readonly record struct FmReferencePair(uint Key, int Value);

/// <summary>
/// A game object as FM's interop layer addresses it: the reference class and the pairs that
/// identify the object. The live gateway turns it into FM's own reference object; nothing outside
/// that gateway holds a game object.
/// </summary>
public sealed class FmReference : IEquatable<FmReference>
{
    public FmReference(string typeName, IReadOnlyList<FmReferencePair> pairs)
    {
        if (string.IsNullOrWhiteSpace(typeName))
        {
            throw new ArgumentException("A reference needs its FM type name.", nameof(typeName));
        }

        TypeName = typeName;
        Pairs = (pairs ?? throw new ArgumentNullException(nameof(pairs))).ToArray();
    }

    public string TypeName { get; }

    public IReadOnlyList<FmReferencePair> Pairs { get; }

    public static FmReference Create(string typeName, params (uint Key, int Value)[] pairs) =>
        new(typeName, pairs.Select(pair => new FmReferencePair(pair.Key, pair.Value)).ToArray());

    public bool TryGetValue(uint key, out int value)
    {
        foreach (var pair in Pairs)
        {
            if (pair.Key == key)
            {
                value = pair.Value;
                return true;
            }
        }

        value = 0;
        return false;
    }

    public bool Equals(FmReference? other) =>
        other is not null
        && string.Equals(TypeName, other.TypeName, StringComparison.Ordinal)
        && Pairs.SequenceEqual(other.Pairs);

    public override bool Equals(object? obj) => Equals(obj as FmReference);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(TypeName, StringComparer.Ordinal);
        foreach (var pair in Pairs)
        {
            hash.Add(pair);
        }

        return hash.ToHashCode();
    }

    public override string ToString() =>
        TypeName + "[" + string.Join(", ", Pairs.Select(pair => FourCharacterCode.Describe(pair.Key) + ":" + pair.Value)) + "]";
}
