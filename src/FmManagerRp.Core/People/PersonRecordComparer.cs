using System.Linq;

namespace FmManagerRp.Core.People;

public static class PersonRecordComparer
{
    public static bool AreSameIdentityAndHistory(PersonRecord? first, PersonRecord? second)
    {
        if (ReferenceEquals(first, second))
        {
            return first is not null;
        }

        if (first is null || second is null)
        {
            return false;
        }

        return AreEquivalent(first with { Traits = null }, second with { Traits = null });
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

        if (first.Identity != second.Identity)
        {
            return false;
        }

        if (first.Traits != second.Traits)
        {
            return false;
        }

        if (first.History is null || second.History is null)
        {
            return first.History is null && second.History is null;
        }

        return first.History.Playing.SequenceEqual(second.History.Playing)
            && first.History.NonPlaying.SequenceEqual(second.History.NonPlaying);
    }
}
