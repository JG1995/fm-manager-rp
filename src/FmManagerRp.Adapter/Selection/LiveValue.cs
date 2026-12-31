using System.Globalization;
using FmManagerRp.Adapter.Interop;

namespace FmManagerRp.Adapter.Selection;

/// <summary>
/// Takes plain values out of FM's answers. Text is handed on exactly as FM supplied it: nothing is
/// trimmed, case-folded or normalised.
/// </summary>
internal static class LiveValue
{
    /// <summary>True when FM answered that the property holds nothing.</summary>
    public static bool IsEmpty(ChannelAnswer answer) =>
        answer.Status == ChannelAnswerStatus.Null
        || (answer.Status == ChannelAnswerStatus.Value && answer.Value is InteropNullValue);

    public static string? Text(ChannelAnswer answer) => Text(ValueOf(answer));

    public static string? Text(InteropValue? value) => (value as InteropStringValue)?.Value;

    /// <summary>The text of a value FM prints itself: text, a whole number, or a type the adapter does not take apart.</summary>
    public static string? DisplayText(InteropValue? value) =>
        value switch
        {
            InteropStringValue text => text.Value,
            InteropIntegerValue number => number.Value.ToString(CultureInfo.InvariantCulture),
            InteropOpaqueValue opaque => opaque.Text,
            _ => null,
        };

    /// <summary>The text of one member of a record; null when the value is no record or the member holds no text.</summary>
    public static string? MemberText(InteropValue? value, string member) =>
        value is InteropRecordValue record && record.Members.TryGetValue(member, out var held) ? Text(held) : null;

    public static bool? Boolean(ChannelAnswer answer) => (ValueOf(answer) as InteropBooleanValue)?.Value;

    public static FmReference? Reference(ChannelAnswer answer) => Reference(ValueOf(answer));

    public static FmReference? Reference(InteropValue? value) => (value as InteropReferenceValue)?.Reference;

    /// <summary>The value FM answered with, or null when it answered with none.</summary>
    public static InteropValue? ValueOf(ChannelAnswer answer) =>
        answer.Status == ChannelAnswerStatus.Value ? answer.Value : null;

    /// <summary>Why an answer is not the <paramref name="expected"/> kind of value.</summary>
    public static string Problem(ChannelAnswer answer, string expected)
    {
        if (answer.Status is not (ChannelAnswerStatus.Value or ChannelAnswerStatus.Null))
        {
            return answer.Error ?? "FM did not answer.";
        }

        return ValueOf(answer) switch
        {
            null or InteropNullValue => $"FM supplied no value where {expected} was expected.",
            InteropInvalidValue invalid => invalid.Error,
            var other => $"FM supplied {Kind(other)} where {expected} was expected.",
        };
    }

    private static string Kind(InteropValue value) =>
        value switch
        {
            InteropStringValue => "text",
            InteropIntegerValue => "a whole number",
            InteropFloatValue => "a number",
            InteropBooleanValue => "a yes/no value",
            InteropListValue => "a list",
            InteropRecordValue => "a record",
            InteropReferenceValue reference => "a " + reference.Reference.TypeName,
            InteropOpaqueValue opaque => "a " + opaque.TypeName,
            _ => "an unknown value",
        };
}
