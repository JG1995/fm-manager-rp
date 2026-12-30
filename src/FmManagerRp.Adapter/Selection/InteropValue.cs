using System.Collections.Generic;

namespace FmManagerRp.Adapter.Selection;

public abstract record InteropValue
{
    public static InteropValue Null { get; } = new InteropNullValue();

    public static InteropValue FromString(string value) => new InteropStringValue(value);

    public static InteropValue FromInteger(long value) => new InteropIntegerValue(value);

    public static InteropValue FromBoolean(bool value) => new InteropBooleanValue(value);
}

public sealed record InteropNullValue : InteropValue;

public sealed record InteropStringValue(string Value) : InteropValue;

public sealed record InteropIntegerValue(long Value) : InteropValue;

public sealed record InteropBooleanValue(bool Value) : InteropValue;

public sealed record InteropListValue(IReadOnlyList<InteropValue> Items) : InteropValue;

public sealed record InteropRecordValue(IReadOnlyDictionary<string, InteropValue> Members) : InteropValue;

public sealed record InteropReferenceValue(int RecordKind, int Index) : InteropValue;

public sealed record InteropInvalidValue(string Error) : InteropValue;
