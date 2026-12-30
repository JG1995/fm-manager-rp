using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FmManagerRp.Adapter.Selection;

namespace FmManagerRp.Adapter.Fm;

/// <summary>
/// Converts FM's typed interop values into the adapter's neutral interop values. History records
/// are normalized to the contract's member names so the core readers never depend on how FM's
/// serialized record keys are localized or abbreviated.
/// </summary>
internal sealed class FmValueConverter
{
    private const int MaxDepth = 4;
    private const int DefaultMaxItems = 4096;

    private readonly FmTypes _types;
    private readonly int _maxItems;

    public FmValueConverter(FmTypes types, int maxItems = DefaultMaxItems)
    {
        _types = types ?? throw new ArgumentNullException(nameof(types));
        _maxItems = maxItems;
    }

    public InteropValue ToInteropValue(object? typedValue, string? memberContext = null) =>
        ConvertValue(typedValue, 0, memberContext);

    private InteropValue ConvertValue(object? typedValue, int depth, string? memberContext)
    {
        if (typedValue is null || depth > MaxDepth)
        {
            return InteropValue.Null;
        }

        try
        {
            if ((bool)_types.TypedIsNull.Invoke(typedValue, null)!)
            {
                return InteropValue.Null;
            }

            var typeName = _types.TypedDataType.Invoke(typedValue, null) is { } dataType
                ? _types.TypeFullName.Invoke(dataType, null) as string
                : null;
            if (string.Equals(typeName, "System.String", StringComparison.Ordinal))
            {
                return InteropValue.FromString(
                    _types.TypedAsString.Invoke(typedValue, null) as string ?? string.Empty);
            }

            if (string.Equals(typeName, "SI.Core.DynamicNumber", StringComparison.Ordinal))
            {
                return ReadNumber(typedValue);
            }

            var boxed = _types.TypedGet.Invoke(typedValue, null);
            if (boxed is null)
            {
                return InteropValue.Null;
            }

            if (IsBoolean(typeName))
            {
                return InteropValue.FromBoolean(ReadBoolean(typedValue, boxed));
            }

            if (IsInteger(typeName))
            {
                return ReadInteger(typedValue, boxed);
            }

            if (_types.TryCastRecord.Invoke(boxed, null) is { } record)
            {
                return CopyRecord(record, depth, memberContext);
            }

            if (_types.TryCastTypedValueList.Invoke(boxed, null) is { } list)
            {
                return CopyList(list, depth, memberContext);
            }

            if (_types.TryCastReference.Invoke(boxed, null) is { } reference)
            {
                return CopyReference(reference);
            }

            return TryUnwrapPrimitive(boxed) is { } primitive
                ? ToPrimitiveValue(primitive)
                : InteropValue.Null;
        }
        catch (Exception)
        {
            return InteropValue.Null;
        }
    }

    private InteropValue CopyList(object list, int depth, string? memberContext)
    {
        var count = Math.Min((int)_types.ListCount.Invoke(list, null)!, _maxItems);
        var items = new List<InteropValue>(count);
        for (var index = 0; index < count; index++)
        {
            var item = _types.ListItem.Invoke(list, new object[] { index });
            items.Add(ConvertValue(item, depth + 1, memberContext));
        }

        return new InteropListValue(items);
    }

    private InteropValue CopyRecord(object record, int depth, string? memberContext)
    {
        var members = new Dictionary<string, InteropValue>(StringComparer.Ordinal);
        var enumerator = _types.RecordEnumeratorMethod.Invoke(record, null)!;
        for (var seen = 0; seen < _maxItems && (bool)_types.EnumeratorMoveNext.Invoke(enumerator, null)!; seen++)
        {
            var entry = _types.EnumeratorCurrent.Invoke(enumerator, null)!;
            var rawKey = (uint)_types.EntryKey.Invoke(entry, null)!;
            var name = _types.DescribeProperty(rawKey);
            var canonical = CanonicalHistoryMember(memberContext, name);
            var value = ConvertValue(_types.EntryValue.Invoke(entry, null), depth + 1, memberContext);
            members[canonical] = value;
        }

        return new InteropRecordValue(members);
    }

    private static InteropValue CopyReference(object reference)
    {
        // A database reference stores its table in the top byte and the record index below.
        var referenceType = reference.GetType();
        var tryGetValue = referenceType.GetMethod("TryGetValue", new[] { typeof(uint), typeof(int).MakeByRefType() });
        if (tryGetValue is null)
        {
            return InteropValue.Null;
        }

        var arguments = new object[] { 1685218662u, 0 };
        if (!(bool)tryGetValue.Invoke(reference, arguments)!)
        {
            return InteropValue.Null;
        }

        var combined = unchecked((uint)(int)arguments[1]);
        var kind = (int)(combined >> 24);
        var index = (int)(combined & 0x00FF_FFFF);
        return new InteropReferenceValue(kind, index);
    }

    private InteropValue ReadNumber(object typedValue)
    {
        var boxed = _types.TypedGet.Invoke(typedValue, null);
        if (boxed is null)
        {
            return InteropValue.Null;
        }

        var number = _types.UnboxNumber.Invoke(boxed, null)!;
        var union = _types.NumberValue.GetValue(number)!;
        switch (Convert.ToInt32(_types.NumberKind.GetValue(number), CultureInfo.InvariantCulture))
        {
            case 0:
                return InteropValue.FromInteger((long)_types.UnionSigned.GetValue(union)!);
            case 1:
                var whole = (ulong)_types.UnionUnsigned.GetValue(union)!;
                return whole <= long.MaxValue
                    ? InteropValue.FromInteger((long)whole)
                    : InteropValue.Null;
            case 2:
                var floating = (double)_types.UnionFloating.GetValue(union)!;
                return double.IsFinite(floating) && Math.Abs(floating) < 1e15
                    ? InteropValue.FromInteger((long)Math.Round(floating))
                    : InteropValue.Null;
            default:
                return InteropValue.Null;
        }
    }

    private bool ReadBoolean(object typedValue, object boxed)
    {
        try
        {
            var result = _types.TypedAs.MakeGenericMethod(typeof(bool)).Invoke(typedValue, null);
            if (result is bool value)
            {
                return value;
            }
        }
        catch (Exception)
        {
            // Fall through to unwrapping the boxed value.
        }

        return TryUnwrapPrimitive(boxed) is bool fallback && fallback;
    }

    private InteropValue ReadInteger(object typedValue, object boxed)
    {
        try
        {
            var result = _types.TypedAs.MakeGenericMethod(typeof(long)).Invoke(typedValue, null);
            if (result is long longValue)
            {
                return InteropValue.FromInteger(longValue);
            }
        }
        catch (Exception)
        {
            // Fall through to unwrapping the boxed value.
        }

        return TryUnwrapPrimitive(boxed) is { } primitive
            ? ToPrimitiveValue(primitive)
            : InteropValue.Null;
    }

    private static object? TryUnwrapPrimitive(object boxed)
    {
        if (boxed is sbyte or short or int or long or byte or ushort or uint or ulong or float or double or bool or string)
        {
            return boxed;
        }

        var type = boxed.GetType();
        var field = type.GetField("m_value", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (field is not null)
        {
            return field.GetValue(boxed);
        }

        var property = type.GetProperty("Value", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        return property?.GetValue(boxed);
    }

    private static InteropValue ToPrimitiveValue(object? primitive)
    {
        switch (primitive)
        {
            case string text:
                return InteropValue.FromString(text);
            case bool boolean:
                return InteropValue.FromBoolean(boolean);
            case sbyte or byte or short or ushort or int or uint or long:
                return InteropValue.FromInteger(System.Convert.ToInt64(primitive, CultureInfo.InvariantCulture));
            case ulong unsigned:
                return unsigned <= long.MaxValue
                    ? InteropValue.FromInteger((long)unsigned)
                    : InteropValue.Null;
            case float single when float.IsFinite(single):
                return InteropValue.FromInteger((long)Math.Round(single));
            case double floating when double.IsFinite(floating) && Math.Abs(floating) < 1e15:
                return InteropValue.FromInteger((long)Math.Round(floating));
            default:
                return InteropValue.Null;
        }
    }

    private static bool IsBoolean(string? typeName) =>
        string.Equals(typeName, "System.Boolean", StringComparison.Ordinal)
        || string.Equals(typeName, "System.Boolean[]", StringComparison.Ordinal);

    private static bool IsInteger(string? typeName) =>
        typeName is "System.SByte" or "System.Int16" or "System.Int32" or "System.Int64"
            or "System.Byte" or "System.UInt16" or "System.UInt32" or "System.UInt64"
            or "System.Single" or "System.Double";

    private static string CanonicalHistoryMember(string? context, string name)
    {
        if (string.IsNullOrEmpty(context))
        {
            return name;
        }

        var normalized = new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        if (string.Equals(context, "CareerStatsPerSeason", StringComparison.Ordinal))
        {
            return normalized switch
            {
                "year" or "season" => "year",
                "team" or "club" or "clubname" or "teamname" => "team",
                "division" or "league" or "competition" or "divisionname" => "division",
                "totalapps" or "appearances" or "apps" or "played" => "total-apps",
                "goals" or "goalscored" => "goals",
                _ => name,
            };
        }

        if (string.Equals(context, "JobHistory", StringComparison.Ordinal))
        {
            return normalized switch
            {
                "year" or "season" or "startyear" => "year",
                "team" or "club" or "clubname" or "teamname" => "team",
                "role" or "job" or "jobstring" or "jobtitle" or "position" or "description" => "position",
                _ => name,
            };
        }

        return name;
    }
}
