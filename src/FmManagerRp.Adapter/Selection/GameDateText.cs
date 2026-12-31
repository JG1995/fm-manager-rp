using System;
using System.Globalization;
using System.Text.RegularExpressions;
using FmManagerRp.Adapter.Interop;

namespace FmManagerRp.Adapter.Selection;

/// <summary>
/// FM's date value as text a reader sees. FM's own text for the value is the name of its type and
/// its packed number; the number holds the year above bit 17 and, in the nine bits below, the day
/// of that year counted from one. A day of zero is a date FM knows only the year of.
/// </summary>
internal static class GameDateText
{
    private static readonly Regex Printed = new(
        @"^GameDate \{ Data1 = (?<data>\d+), Type = FmdateSiDate \}$",
        RegexOptions.CultureInvariant);

    /// <summary>
    /// The text of a value FM prints itself, with one of FM's dates as day, month and year. A date
    /// the adapter cannot take apart is shown as FM prints it; null when there is no value to show.
    /// </summary>
    public static string? Format(InteropValue? value)
    {
        var printed = LiveValue.DisplayText(value);
        if (value is not InteropOpaqueValue { TypeName: SelectionContract.ManagerCreation.GameDateType } || printed is null)
        {
            return printed;
        }

        var match = Printed.Match(printed);
        if (!match.Success || !long.TryParse(match.Groups["data"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var data))
        {
            return printed;
        }

        var year = (int)(data >> 17);
        var dayOfYear = (int)((data >> 8) & 0x1FF);
        if (year is < 1 or > 9999 || dayOfYear > (DateTime.IsLeapYear(year) ? 366 : 365))
        {
            return printed;
        }

        return dayOfYear == 0
            ? year.ToString(CultureInfo.InvariantCulture)
            : new DateTime(year, 1, 1).AddDays(dayOfYear - 1).ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
    }
}
