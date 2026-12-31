using System.Collections.Generic;

namespace FmManagerRp.Core.People;

/// <summary>
/// Compares people by what FM says about them. The record hint is never compared, because two people
/// are not the same person for sharing a place in a career, and one person can move.
/// </summary>
public static class PersonRecordComparer
{
    /// <summary>
    /// True when <paramref name="live"/> is still the person that was <paramref name="captured"/> and
    /// nothing captured was lost: the same unique id, name and surname, and every captured playing
    /// and non-playing row still there, as often as it was captured. Rows FM added since are its own
    /// and lose nothing, and neither the rows' order nor what only describes the person is compared.
    /// </summary>
    public static bool KeepsIdentityAndHistoryOf(PersonRecord? live, PersonRecord? captured)
    {
        if (live is null || captured is null || live.Identity != captured.Identity)
        {
            return false;
        }

        if (live.History is null || captured.History is null)
        {
            // An unread history holds no rows to compare; two unread ones tell no difference.
            return live.History is null && captured.History is null;
        }

        return HoldsEvery(live.History.Playing, captured.History.Playing)
            && HoldsEvery(live.History.NonPlaying, captured.History.NonPlaying);
    }

    private static bool HoldsEvery<TRow>(IReadOnlyList<TRow> live, IReadOnlyList<TRow> captured)
        where TRow : notnull
    {
        var left = new Dictionary<TRow, int>();
        foreach (var row in live)
        {
            left[row] = left.GetValueOrDefault(row) + 1;
        }

        foreach (var row in captured)
        {
            if (left.GetValueOrDefault(row) == 0)
            {
                return false;
            }

            left[row]--;
        }

        return true;
    }
}
