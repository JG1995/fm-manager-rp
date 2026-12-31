using System.Linq;

namespace FmManagerRp.Core.People;

/// <summary>
/// Compares people by what FM says about them. The record hint is never compared, because two people
/// are not the same person for sharing a place in a career, and one person can move.
/// </summary>
public static class PersonRecordComparer
{
    public static bool AreSameIdentityAndHistory(PersonRecord? first, PersonRecord? second)
    {
        if (first is null || second is null)
        {
            return false;
        }

        return first.Identity == second.Identity && HaveSameHistory(first.History, second.History);
    }

    public static bool AreEquivalent(PersonRecord? first, PersonRecord? second)
    {
        if (ReferenceEquals(first, second))
        {
            return true;
        }

        if (first is null || second is null)
        {
            return false;
        }

        return first.Identity == second.Identity
            && first.Details == second.Details
            && first.Traits == second.Traits
            && HaveSameHistory(first.History, second.History);
    }

    private static bool HaveSameHistory(PersonHistory? first, PersonHistory? second)
    {
        if (first is null || second is null)
        {
            return first is null && second is null;
        }

        return first.Playing.SequenceEqual(second.Playing)
            && first.NonPlaying.SequenceEqual(second.NonPlaying);
    }
}
