using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Tests.TestSupport;

/// <summary>Builds the invented people the core tests reason about, shaped the way FM supplies them.</summary>
internal static class TestPeople
{
    /// <summary>A real, readable person. A null <paramref name="history"/> means an empty history, not an unreadable one.</summary>
    public static PersonRecord Record(
        int uid,
        string name,
        string surname,
        PersonHistory? history = null,
        PersonTraits? traits = null,
        PersonDetails? details = null,
        int? recordHint = null) =>
        new(
            new PersonIdentity(uid, name, surname),
            history ?? PersonHistory.Empty,
            traits ?? PersonTraits.Real,
            details,
            recordHint);

    public static PersonSummary Summary(
        int uid,
        string name,
        string surname,
        PersonTraits? traits = null,
        PersonDetails? details = null,
        int? recordHint = null) =>
        new(new PersonIdentity(uid, name, surname), traits ?? PersonTraits.Real, details, recordHint);

    /// <summary>The search-result row FM would have supplied for <paramref name="person"/> before its history was read.</summary>
    public static PersonSummary SummaryOf(PersonRecord person) =>
        new(person.Identity, person.Traits, person.Details, person.RecordHint);
}
