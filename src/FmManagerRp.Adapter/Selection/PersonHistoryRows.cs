using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using FmManagerRp.Adapter.Interop;

namespace FmManagerRp.Adapter.Selection;

/// <summary>A season of a playing history, before the names of its team and division are read.</summary>
/// <param name="RowName">The row's own text for the club, for a row whose team has no name to read.</param>
internal sealed record PlayingHistoryRow(string Season, FmReference? Team, string RowName, FmReference? Division, int Appearances, int Goals);

/// <summary>A job of a non-playing history, before the names of its team and job are read.</summary>
/// <param name="Job">The job as an object to ask for its text.</param>
/// <param name="JobText">The job's text, when the job arrived as a record that already holds it.</param>
internal sealed record NonPlayingHistoryRow(string Period, FmReference? Team, FmReference? Job, string? JobText);

/// <summary>
/// Takes a person's two history lists apart. An empty answer is an empty history, which is valid.
/// Anything else that is not a list of complete rows is unreadable, and an unreadable history is
/// never handed on as an empty one. Nor is a history cut short: a list of which only the first
/// rows were copied is unreadable too.
/// </summary>
internal static class PersonHistoryRows
{
    public static bool TryReadPlaying(
        ChannelAnswer answer,
        [NotNullWhen(true)] out IReadOnlyList<PlayingHistoryRow>? rows,
        [NotNullWhen(false)] out string? problem)
    {
        rows = null;
        if (!TryReadRecords(answer, out var records, out problem))
        {
            return false;
        }

        var read = new List<PlayingHistoryRow>(records.Count);
        for (var index = 0; index < records.Count; index++)
        {
            var row = records[index];
            var longSeason = LiveValue.DisplayText(Member(row, SelectionContract.PlayingRow.SeasonYearLong));
            var yearSeason = LiveValue.DisplayText(Member(row, SelectionContract.PlayingRow.SeasonYear));
            var season = NonEmpty(longSeason) ?? NonEmpty(yearSeason) ?? longSeason ?? yearSeason;
            if (season is null)
            {
                problem = RowLacks(
                    index,
                    $"season in '{SelectionContract.PlayingRow.SeasonYearLong}' or '{SelectionContract.PlayingRow.SeasonYear}'");
                return false;
            }

            if (!TryReadCount(row, index, SelectionContract.PlayingRow.Appearances, out var appearances, out problem)
                || !TryReadCount(row, index, SelectionContract.PlayingRow.Goals, out var goals, out problem))
            {
                return false;
            }

            read.Add(new PlayingHistoryRow(
                season,
                LiveValue.Reference(Member(row, SelectionContract.PlayingRow.Team)),
                LiveValue.Text(Member(row, SelectionContract.PlayingRow.Name)) ?? string.Empty,
                LiveValue.Reference(Member(row, SelectionContract.PlayingRow.Division)),
                appearances,
                goals));
        }

        rows = read;
        return true;
    }

    public static bool TryReadNonPlaying(
        ChannelAnswer answer,
        [NotNullWhen(true)] out IReadOnlyList<NonPlayingHistoryRow>? rows,
        [NotNullWhen(false)] out string? problem)
    {
        rows = null;
        if (!TryReadRecords(answer, out var records, out problem))
        {
            return false;
        }

        var read = new List<NonPlayingHistoryRow>(records.Count);
        for (var index = 0; index < records.Count; index++)
        {
            var row = records[index];
            var period = LiveValue.DisplayText(Member(row, SelectionContract.NonPlayingRow.DateYearsRange));
            if (period is null)
            {
                problem = RowLacks(index, $"period in '{SelectionContract.NonPlayingRow.DateYearsRange}'");
                return false;
            }

            var job = Member(row, SelectionContract.NonPlayingRow.ContextJob);
            read.Add(new NonPlayingHistoryRow(
                period,
                LiveValue.Reference(Member(row, SelectionContract.NonPlayingRow.Team)),
                LiveValue.Reference(job),
                LiveValue.MemberText(job, SelectionContract.Job.JobString)));
        }

        rows = read;
        return true;
    }

    private static bool TryReadRecords(
        ChannelAnswer answer,
        [NotNullWhen(true)] out IReadOnlyList<InteropRecordValue>? records,
        [NotNullWhen(false)] out string? problem)
    {
        records = null;
        problem = null;
        if (LiveValue.IsEmpty(answer))
        {
            records = Array.Empty<InteropRecordValue>();
            return true;
        }

        if (LiveValue.ValueOf(answer) is not InteropListValue list)
        {
            problem = LiveValue.Problem(answer, "a list");
            return false;
        }

        if (!list.IsComplete)
        {
            problem = "FM's history has " + list.TotalCount.ToString(CultureInfo.InvariantCulture)
                + " rows, more than the adapter reads.";
            return false;
        }

        var rows = new List<InteropRecordValue>(list.Items.Count);
        foreach (var item in list.Items)
        {
            if (item is not InteropRecordValue row)
            {
                problem = "Row " + Number(rows.Count) + " is not a record.";
                return false;
            }

            rows.Add(row);
        }

        records = rows;
        return true;
    }

    // A count FM leaves empty is zero. A row without the member, or with something else in it, is
    // not a row the adapter knows.
    private static bool TryReadCount(
        InteropRecordValue row,
        int index,
        string member,
        out int count,
        [NotNullWhen(false)] out string? problem)
    {
        count = 0;
        problem = null;
        switch (Member(row, member))
        {
            case InteropNullValue:
                return true;
            case InteropIntegerValue { Value: >= int.MinValue and <= int.MaxValue } number:
                count = (int)number.Value;
                return true;
            default:
                problem = RowLacks(index, $"whole number in '{member}'");
                return false;
        }
    }

    private static InteropValue? Member(InteropRecordValue row, string member) =>
        row.Members.TryGetValue(member, out var value) ? value : null;

    private static string? NonEmpty(string? text) => string.IsNullOrEmpty(text) ? null : text;

    private static string RowLacks(int index, string what) => "Row " + Number(index) + " has no " + what + ".";

    private static string Number(int index) => (index + 1).ToString(CultureInfo.InvariantCulture);
}
