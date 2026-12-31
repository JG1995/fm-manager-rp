using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class PersonEligibilityTests
{
    private static readonly PersonRecord Person = TestPeople.Record(10, "José Müller", "Müller");

    [Fact]
    public void ReadableRealPerson_IsEligibleAsSummaryAndAsRecord()
    {
        AssertEligible(PersonEligibility.EvaluateSummary(TestPeople.SummaryOf(Person)));
        AssertEligible(PersonEligibility.Evaluate(Person));
    }

    [Fact]
    public void UnreadablePerson_IsIneligible()
    {
        AssertIneligible("The person's data is unreadable.", PersonEligibility.EvaluateSummary(null));
        AssertIneligible("The person's data is unreadable.", PersonEligibility.Evaluate(null));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void NonPositiveUid_IsIneligible(int uid)
    {
        var person = Person with { Identity = Person.Identity with { Uid = uid } };

        AssertIneligible("The person identifier is invalid.", PersonEligibility.EvaluateSummary(TestPeople.SummaryOf(person)));
        AssertIneligible("The person identifier is invalid.", PersonEligibility.Evaluate(person));
    }

    [Fact]
    public void MissingIdentity_IsIneligibleInsteadOfThrowing()
    {
        var person = Person with { Identity = null! };

        AssertIneligible("The person identifier is invalid.", PersonEligibility.EvaluateSummary(TestPeople.SummaryOf(person)));
        AssertIneligible("The person identifier is invalid.", PersonEligibility.Evaluate(person));
    }

    [Fact]
    public void MissingTraits_IsIneligible()
    {
        var person = Person with { Traits = null };

        AssertIneligible(
            "The person's eligibility data is unavailable.",
            PersonEligibility.EvaluateSummary(TestPeople.SummaryOf(person)));
        AssertIneligible("The person's eligibility data is unavailable.", PersonEligibility.Evaluate(person));
    }

    [Theory]
    [InlineData(true, false, false, "Generated people cannot be selected.")]
    [InlineData(false, true, false, "Newgens cannot be selected.")]
    [InlineData(false, false, true, "Human-managed people cannot be selected.")]
    public void GeneratedNewgenOrHumanManagedPerson_IsIneligibleWithItsReason(
        bool isGenerated,
        bool isNewgen,
        bool isHumanManaged,
        string expectedReason)
    {
        var person = Person with { Traits = new PersonTraits(isGenerated, isNewgen, isHumanManaged, false) };

        AssertIneligible(expectedReason, PersonEligibility.EvaluateSummary(TestPeople.SummaryOf(person)));
        AssertIneligible(expectedReason, PersonEligibility.Evaluate(person));
    }

    [Fact]
    public void RetiredRealPerson_RemainsEligible()
    {
        var person = Person with { Traits = new PersonTraits(false, false, false, true) };

        AssertEligible(PersonEligibility.EvaluateSummary(TestPeople.SummaryOf(person)));
        AssertEligible(PersonEligibility.Evaluate(person));
    }

    [Theory]
    [InlineData("", "Müller", "FM supplies no name for this person.")]
    [InlineData("José Müller", " ", "FM supplies no name for this person.")]
    [InlineData(
        "Neymar",
        "Neymar",
        "FM supplies only a single name for this person, so the first and second name cannot be filled.")]
    [InlineData("Pelé", "Nascimento", "FM's names for this person cannot be split into a first and a second name.")]
    public void NameThatCannotFillTheManagerNames_IsIneligibleWithTheNamingReason(
        string name,
        string surname,
        string expectedReason)
    {
        var person = Person with { Identity = new PersonIdentity(10, name, surname) };

        AssertIneligible(expectedReason, PersonEligibility.EvaluateSummary(TestPeople.SummaryOf(person)));
        AssertIneligible(expectedReason, PersonEligibility.Evaluate(person));
    }

    [Fact]
    public void GeneratedPersonWithSingleName_ReportsTheKindOfPersonFirst()
    {
        var person = Person with
        {
            Identity = new PersonIdentity(10, "Neymar", "Neymar"),
            Traits = new PersonTraits(true, false, false, false),
        };

        AssertIneligible("Generated people cannot be selected.", PersonEligibility.Evaluate(person));
    }

    [Fact]
    public void UnreadHistory_MakesTheRecordIneligibleButNotTheSummary()
    {
        var person = Person with { History = null };

        AssertIneligible("The person's history is unreadable.", PersonEligibility.Evaluate(person));
        AssertEligible(PersonEligibility.EvaluateSummary(TestPeople.SummaryOf(person)));
    }

    [Fact]
    public void EmptyHistory_IsValid()
    {
        AssertEligible(PersonEligibility.Evaluate(Person with { History = PersonHistory.Empty }));
    }

    [Fact]
    public void MissingDetails_DoNotAffectEligibility()
    {
        var person = Person with { Details = null };

        AssertEligible(PersonEligibility.EvaluateSummary(TestPeople.SummaryOf(person)));
        AssertEligible(PersonEligibility.Evaluate(person));
    }

    private static void AssertEligible(EligibilityDecision decision)
    {
        Assert.True(decision.IsEligible);
        Assert.Null(decision.Reason);
    }

    private static void AssertIneligible(string expectedReason, EligibilityDecision decision)
    {
        Assert.False(decision.IsEligible);
        Assert.Equal(expectedReason, decision.Reason);
    }
}
