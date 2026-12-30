using System;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class PersonEligibilityTests
{
    private static readonly PersonIdentity Identity = new(10, "José", "Müller", "José");

    [Fact]
    public void Evaluate_ReadableRealPerson_IsEligible()
    {
        var person = new PersonRecord(Identity, PersonHistory.Empty, PersonTraits.Real);

        var decision = PersonEligibility.Evaluate(person);

        Assert.True(decision.IsEligible);
        Assert.Null(decision.Reason);
    }

    [Fact]
    public void Evaluate_NullPerson_IsIneligibleWithReason()
    {
        var decision = PersonEligibility.Evaluate(null);

        Assert.False(decision.IsEligible);
        Assert.False(string.IsNullOrWhiteSpace(decision.Reason));
    }

    [Fact]
    public void Evaluate_MissingTraits_IsIneligibleWithReason()
    {
        var person = new PersonRecord(Identity, PersonHistory.Empty);

        var decision = PersonEligibility.Evaluate(person);

        Assert.False(decision.IsEligible);
        Assert.Contains("eligibility", decision.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(true, false, false, "generated")]
    [InlineData(false, true, false, "newgen")]
    [InlineData(false, false, true, "human-managed")]
    public void Evaluate_IneligibleTrait_IsIneligibleWithReason(
        bool isGenerated,
        bool isNewgen,
        bool isHumanManaged,
        string expectedReason)
    {
        var traits = new PersonTraits(isGenerated, isNewgen, isHumanManaged, false);

        var decision = PersonEligibility.Evaluate(new PersonRecord(Identity, PersonHistory.Empty, traits));

        Assert.False(decision.IsEligible);
        Assert.Contains(expectedReason, decision.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Evaluate_RetiredRealPerson_RemainsEligible()
    {
        var traits = new PersonTraits(false, false, false, true);

        var decision = PersonEligibility.Evaluate(new PersonRecord(Identity, PersonHistory.Empty, traits));

        Assert.True(decision.IsEligible);
        Assert.Null(decision.Reason);
    }

    [Fact]
    public void Evaluate_MissingHistory_IsIneligibleRatherThanEmpty()
    {
        var person = new PersonRecord(Identity, History: null, PersonTraits.Real);

        var decision = PersonEligibility.Evaluate(person);

        Assert.False(decision.IsEligible);
        Assert.Contains("history", decision.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("", "Müller")]
    [InlineData("José", " ")]
    public void Evaluate_IncompleteIdentity_IsIneligible(string firstName, string secondName)
    {
        var person = new PersonRecord(
            new PersonIdentity(10, firstName, secondName, string.Empty),
            PersonHistory.Empty,
            PersonTraits.Real);

        var decision = PersonEligibility.Evaluate(person);

        Assert.False(decision.IsEligible);
        Assert.Contains("identity", decision.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Evaluate_InvalidUid_IsIneligible(int uid)
    {
        var person = new PersonRecord(
            new PersonIdentity(uid, "José", "Müller", string.Empty),
            PersonHistory.Empty,
            PersonTraits.Real);

        var decision = PersonEligibility.Evaluate(person);

        Assert.False(decision.IsEligible);
        Assert.Contains("identifier", decision.Reason, StringComparison.OrdinalIgnoreCase);
    }
}
