using System;
using System.Collections.Generic;
using System.Globalization;
using FmManagerRp.Adapter.Interop;

namespace FmManagerRp.Adapter.Fm;

/// <summary>
/// Copies FM's typed values into the adapter's neutral values. FM pools the values it delivers and
/// reuses them once its handler returns, so a value is copied whole inside the hook that sees it.
/// A value that cannot be read becomes an invalid value, never a null: unknown is not empty.
/// </summary>
internal sealed class FmValueConverter
{
    private const int MaxDepth = 5;
    // A list is copied inside FM's hook on its main thread, and a search can match tens of
    // thousands of people. A page of results and a person's history are far below this.
    private const int MaxListItems = 256;
    private const int MaxRecordMembers = 512;

    private readonly FmInteropTypes _types;
    private readonly Dictionary<uint, string> _memberNames = new();

    public FmValueConverter(FmInteropTypes types)
    {
        _types = types ?? throw new ArgumentNullException(nameof(types));
    }

    public InteropValue Convert(object? typedValue) => Convert(typedValue, 0);

    /// <summary>The class and pairs of one of FM's own reference objects.</summary>
    public FmReference DescribeReference(object reference)
    {
        var type = _types.ObjectGetIl2CppType.Invoke(reference, null)
            ?? throw new InvalidOperationException("The reference has no type.");
        var typeName = _types.TypeFullName.Invoke(type, null) as string
            ?? throw new InvalidOperationException("The reference type has no name.");
        var list = _types.ReferencePairs.GetValue(reference);
        var pairs = new List<FmReferencePair>();
        if (list is not null)
        {
            var count = (int)_types.PairListCount.Invoke(list, null)!;
            for (var index = 0; index < count; index++)
            {
                var pair = _types.PairListItem.Invoke(list, new object[] { index })!;
                pairs.Add(new FmReferencePair((uint)_types.PairId.GetValue(pair)!, (int)_types.PairValue.GetValue(pair)!));
            }
        }

        return new FmReference(typeName, pairs);
    }

    /// <summary>The name FM gives a property or record member, or its four-character code.</summary>
    public string DescribeMember(uint id)
    {
        if (_memberNames.TryGetValue(id, out var cached))
        {
            return cached;
        }

        var name = FourCharacterCode.Describe(id);
        try
        {
            var property = _types.PropertyIdConstructor.Invoke(new object[] { id });
            if (PropertyName(_types.PropertyIdToString.Invoke(property, null) as string) is { Length: > 0 } described)
            {
                name = described;
            }
        }
        catch (Exception)
        {
            // An id FM has no name for keeps its code.
        }

        _memberNames[id] = name;
        return name;
    }

    /// <summary>FM prints a property as <c>Name:number</c>; the name is the part before the colon.</summary>
    public static string? PropertyName(string? printed)
    {
        if (string.IsNullOrEmpty(printed))
        {
            return null;
        }

        var separator = printed.IndexOf(':');
        return separator < 0 ? printed : printed.Substring(0, separator);
    }

    private InteropValue Convert(object? typedValue, int depth)
    {
        if (typedValue is null)
        {
            return InteropValue.Null;
        }

        try
        {
            if ((bool)_types.TypedIsNull.Invoke(typedValue, null)!)
            {
                return InteropValue.Null;
            }

            if (depth > MaxDepth)
            {
                return new InteropInvalidValue("The value is nested deeper than the adapter reads.");
            }

            var dataType = _types.TypedDataType.Invoke(typedValue, null);
            var typeName = dataType is null ? null : _types.TypeFullName.Invoke(dataType, null) as string;
            switch (typeName)
            {
                case "System.String":
                    // FM weaves links to its records into text; a name arrives as one such link.
                    return InteropValue.FromString(EmbeddedText.Plain(Text(typedValue)));
                case "SI.Core.DynamicNumber":
                    return ReadNumber(typedValue);
                case "SI.Bindable.NullReference":
                    // FM's own marker for "no object here", as it answers the club of a person without one.
                    return InteropValue.Null;
                case "System.Boolean":
                    return ReadBoolean(typedValue);
                case "System.SByte" or "System.Int16" or "System.Int32" or "System.Int64"
                    or "System.Byte" or "System.UInt16" or "System.UInt32" or "System.UInt64":
                    return long.TryParse(Text(typedValue), NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole)
                        ? InteropValue.FromInteger(whole)
                        : new InteropInvalidValue($"FM's {typeName} value is not a whole number.");
                case "System.Single" or "System.Double":
                    return double.TryParse(Text(typedValue), NumberStyles.Float, CultureInfo.InvariantCulture, out var real)
                        ? new InteropFloatValue(real)
                        : new InteropInvalidValue($"FM's {typeName} value is not a number.");
                default:
                    break;
            }

            var boxed = _types.TypedGet.Invoke(typedValue, null);
            if (boxed is null)
            {
                return new InteropInvalidValue($"FM's {typeName ?? "unknown"} value could not be read.");
            }

            if (dataType is not null && (bool)_types.TypeIsEnum.Invoke(dataType, null)!)
            {
                return InteropValue.FromInteger((long)_types.ConvertToInt64.Invoke(null, new[] { boxed })!);
            }

            // A dynamic reference is a record, so records are tried before references.
            if (_types.TryCastRecord.Invoke(boxed, null) is { } record)
            {
                return CopyRecord(record, depth);
            }

            if (_types.TryCastTypedValueList.Invoke(boxed, null) is { } list)
            {
                return CopyList(list, depth);
            }

            if (_types.TryCastReference.Invoke(boxed, null) is { } reference)
            {
                return InteropValue.FromReference(DescribeReference(reference));
            }

            return new InteropOpaqueValue(typeName ?? "unknown", Text(typedValue));
        }
        catch (Exception exception)
        {
            return new InteropInvalidValue($"FM's value could not be read: {GameFailure.Reason(exception)}");
        }
    }

    private string Text(object typedValue) => _types.TypedAsString.Invoke(typedValue, null) as string ?? string.Empty;

    private InteropValue ReadBoolean(object typedValue)
    {
        // The boxed value unboxes to a bool; FM's own text for it is the fallback.
        try
        {
            if (_types.TypedGet.Invoke(typedValue, null) is { } boxed)
            {
                return InteropValue.FromBoolean((bool)_types.UnboxBoolean.Invoke(boxed, null)!);
            }
        }
        catch (Exception)
        {
            // Fall through to the text.
        }

        return bool.TryParse(Text(typedValue), out var value)
            ? InteropValue.FromBoolean(value)
            : new InteropInvalidValue("FM's boolean value could not be read.");
    }

    private InteropValue ReadNumber(object typedValue)
    {
        var boxed = _types.TypedGet.Invoke(typedValue, null);
        if (boxed is null)
        {
            return new InteropInvalidValue("FM's number could not be read.");
        }

        var number = _types.UnboxNumber.Invoke(boxed, null)!;
        var union = _types.NumberValue.GetValue(number)!;
        switch (System.Convert.ToInt32(_types.NumberKind.GetValue(number), CultureInfo.InvariantCulture))
        {
            case 0:
                return InteropValue.FromInteger((long)_types.NumberSigned.GetValue(union)!);
            case 1:
                var unsigned = (ulong)_types.NumberUnsigned.GetValue(union)!;
                return unsigned <= long.MaxValue
                    ? InteropValue.FromInteger((long)unsigned)
                    : new InteropInvalidValue("FM's number is outside the range the adapter reads.");
            case 2:
                var floating = (double)_types.NumberFloating.GetValue(union)!;
                return double.IsFinite(floating)
                    ? new InteropFloatValue(floating)
                    : new InteropInvalidValue("FM's number is not finite.");
            default:
                return new InteropInvalidValue("FM's number has a kind the adapter does not know.");
        }
    }

    private InteropValue CopyList(object list, int depth)
    {
        // Only the first items are copied; the value says how many the list has.
        var count = (int)_types.TypedValueListCount.Invoke(list, null)!;
        var copied = Math.Min(count, MaxListItems);
        var items = new List<InteropValue>(copied);
        for (var index = 0; index < copied; index++)
        {
            items.Add(Convert(_types.TypedValueListItem.Invoke(list, new object[] { index }), depth + 1));
        }

        return new InteropListValue(items, count);
    }

    private InteropValue CopyRecord(object record, int depth)
    {
        var members = new Dictionary<string, InteropValue>(StringComparer.Ordinal);
        var enumerator = _types.RecordGetEnumerator.Invoke(record, null)!;
        while ((bool)_types.RecordMoveNext.Invoke(enumerator, null)!)
        {
            if (members.Count >= MaxRecordMembers)
            {
                return new InteropInvalidValue("FM's record has more members than the adapter reads.");
            }

            var entry = _types.RecordCurrent.Invoke(enumerator, null)!;
            var name = DescribeMember((uint)_types.RecordEntryKey.Invoke(entry, null)!);
            members[name] = Convert(_types.RecordEntryValue.Invoke(entry, null), depth + 1);
        }

        return new InteropRecordValue(members);
    }
}
