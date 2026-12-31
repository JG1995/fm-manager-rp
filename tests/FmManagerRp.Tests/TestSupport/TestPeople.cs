using FmManagerRp.Core.ManagerCreation;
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

    /// <summary>A persona put together by hand: the names, what is filled besides them, and what is left to the user.</summary>
    public static ManagerPersona Persona(
        string firstName,
        string secondName,
        bool? isFemale = null,
        bool fillsDateOfBirth = false,
        params PersonaField[] leftToUser) =>
        new(firstName, secondName, isFemale, fillsDateOfBirth, leftToUser);

    /// <summary>The search-result row FM would have supplied for <paramref name="person"/> before its history was read.</summary>
    public static PersonSummary SummaryOf(PersonRecord person) =>
        new(person.Identity, person.Traits, person.Details, person.RecordHint);
}
