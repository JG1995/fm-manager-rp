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

public sealed record InteropListValue(IReadOnlyList<InteropValue> Items) : InteropValue;

public sealed record InteropRecordValue(IReadOnlyDictionary<string, InteropValue> Members) : InteropValue;

/// <summary>A number FM holds as floating point, such as an average rating.</summary>
public sealed record InteropFloatValue(double Value) : InteropValue;

/// <summary>A game object, such as a person on a list or a team in a history row.</summary>
public sealed record InteropReferenceValue(FmReference Reference) : InteropValue
{
    private static readonly uint DatabaseRecordKey = FourCharacterCode.Of("dref");

    /// <summary>
    /// The database record the reference names: its table in the top byte and its index in the
    /// career below. False for a reference that is not a database record.
    /// </summary>
    public bool TryGetDatabaseRecord(out int table, out int index)
    {
        if (Reference.TryGetValue(DatabaseRecordKey, out var packed))
        {
            var value = unchecked((uint)packed);
            table = (int)(value >> 24);
            index = (int)(value & 0x00FF_FFFF);
            return true;
        }

        table = 0;
        index = 0;
        return false;
    }
}

/// <summary>
/// A value of a type the adapter does not take apart, such as a date. Its text is what FM itself
/// prints for it.
/// </summary>
public sealed record InteropOpaqueValue(string TypeName, string Text) : InteropValue;

public sealed record InteropInvalidValue(string Error) : InteropValue;
