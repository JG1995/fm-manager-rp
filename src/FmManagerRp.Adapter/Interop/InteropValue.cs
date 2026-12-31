using System;
using System.Collections.Generic;

namespace FmManagerRp.Adapter.Interop;

public abstract record InteropValue
{
    public static InteropValue Null { get; } = new InteropNullValue();

    public static InteropValue FromString(string value) => new InteropStringValue(value);

    public static InteropValue FromInteger(long value) => new InteropIntegerValue(value);

    public static InteropValue FromBoolean(bool value) => new InteropBooleanValue(value);

    public static InteropValue FromReference(FmReference reference) => new InteropReferenceValue(reference);
}

public sealed record InteropNullValue : InteropValue;

public sealed record InteropStringValue(string Value) : InteropValue;

public sealed record InteropIntegerValue(long Value) : InteropValue;

public sealed record InteropBooleanValue(bool Value) : InteropValue;

/// <summary>
/// A list of FM's, or its first items: a list can be far longer than anything the adapter uses, so
/// only its start is copied. <see cref="TotalCount"/> is how many items FM's list has.
/// </summary>
public sealed record InteropListValue : InteropValue
{
    /// <summary>A list that holds every item of FM's.</summary>
    public InteropListValue(IReadOnlyList<InteropValue> items)
        : this(items, (items ?? throw new ArgumentNullException(nameof(items))).Count)
    {
    }

    /// <summary>The first items of a list of <paramref name="totalCount"/>.</summary>
    public InteropListValue(IReadOnlyList<InteropValue> items, int totalCount)
    {
        Items = items ?? throw new ArgumentNullException(nameof(items));
        if (totalCount < items.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(totalCount), totalCount, "A list holds no more items than FM's list has.");
        }

        TotalCount = totalCount;
    }

    public IReadOnlyList<InteropValue> Items { get; }

    public int TotalCount { get; }

    /// <summary>True when <see cref="Items"/> is all of FM's list.</summary>
    public bool IsComplete => TotalCount == Items.Count;
}

public sealed record InteropRecordValue(IReadOnlyDictionary<string, InteropValue> Members) : InteropValue;

/// <summary>A number FM holds as floating point, such as an average rating.</summary>
public sealed record InteropFloatValue(double Value) : InteropValue;

/// <summary>A game object, such as a person on a list or a team in a history row.</summary>
public sealed record InteropReferenceValue(FmReference Reference) : InteropValue;

/// <summary>
/// A value of a type the adapter does not take apart, such as a date. Its text is what FM itself
/// prints for it.
/// </summary>
public sealed record InteropOpaqueValue(string TypeName, string Text) : InteropValue;

public sealed record InteropInvalidValue(string Error) : InteropValue;
