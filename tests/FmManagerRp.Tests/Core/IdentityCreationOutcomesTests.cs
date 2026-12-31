using System;
using FmManagerRp.Core.Creation;
using Xunit;

namespace FmManagerRp.Tests.Core;

/// <summary>What the user is told about applying a selection and about the identity operation that follows.</summary>
public sealed class IdentityCreationOutcomesTests
{
    [Theory]
    [InlineData(new string[0], "Filled from Mia O'Neil. Review the fields and continue as usual.")]
    [InlineData(new[] { "Pronouns" }, "Filled from Mia O'Neil. Pick Pronouns yourself, review the rest, and continue as usual.")]
    [InlineData(
        new[] { "Nationality", "City of birth" },
        "Filled from Mia O'Neil. Pick Nationality and City of birth yourself, review the rest, and continue as usual.")]
    [InlineData(
        new[] { "Pronouns", "Nationality", "City of birth" },
        "Filled from Mia O'Neil. Pick Pronouns, Nationality and City of birth yourself, review the rest, and continue as usual.")]
    public void AppliedSelection_ListsTheFieldsLeftToTheUser(string[] unfilled, string expected)
    {
        var applied = new SelectionApplyOutcome(SelectionApplyStatus.Applied, null, null, unfilled, null);

        Assert.Equal(expected, applied.Describe("Mia O'Neil"));
    }

    [Fact]
    public void ManagerFmNeverReported_IsWordedAsStillPending_NotAsAFailure()
    {
        var words = IdentityCreationOutcome.DescribeNoManagerReported(TimeSpan.FromMinutes(10));

        Assert.Equal(
            "FM did not report the new manager within 10 minutes. The existing-person operation stays pending "
            + "and is checked again when the career is loaded or continued.",
            words);
        Assert.DoesNotContain("failed", words, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SelectionThatWasNotApplied_SaysWhy()
    {
        Assert.Equal(
            "The journal could not be written.",
            SelectionApplyOutcome.Failed("The journal could not be written.").Describe("Mia O'Neil"));
        Assert.Equal(
            "Unsupported game build '27.3.0'.",
            SelectionApplyOutcome.Rejected("Unsupported game build '27.3.0'.").Describe("Mia O'Neil"));
        Assert.Equal(
            "The selection could not be applied.",
            new SelectionApplyOutcome(SelectionApplyStatus.Rejected, null, null, Array.Empty<string>(), null)
                .Describe("Mia O'Neil"));
    }

    [Theory]
    [InlineData(
        IdentityCreationStatus.Verified,
        true,
        null,
        "Manager identity verified. The original person is unchanged and the operation is ready for history transfer.")]
    [InlineData(IdentityCreationStatus.Verified, false, null, "Manager identity verified. The operation is ready for history transfer.")]
    [InlineData(
        IdentityCreationStatus.Failed,
        true,
        "The new manager's name does not match the selected person. The original is unchanged. The operation is not ready for history transfer.",
        "Identity creation failed: The new manager's name does not match the selected person. The original is unchanged. "
        + "The operation is not ready for history transfer.")]
    [InlineData(IdentityCreationStatus.Failed, false, null, "Identity creation failed: no reason was given.")]
    [InlineData(IdentityCreationStatus.Cancelled, true, null, "Manager creation was cancelled; the original person is unchanged.")]
    [InlineData(
        IdentityCreationStatus.Cancelled,
        false,
        null,
        "Manager creation was cancelled; no existing-person operation is pending.")]
    [InlineData(
        IdentityCreationStatus.Abandoned,
        true,
        null,
        "The existing-person selection was not used for a manager and is no longer pending; the original person is unchanged.")]
    [InlineData(
        IdentityCreationStatus.Abandoned,
        false,
        null,
        "An earlier existing-person selection was not used for a manager and is no longer pending.")]
    [InlineData(
        IdentityCreationStatus.Unreadable,
        false,
        "FM did not answer the read of 'GameCurrentManager'.",
        "The new manager could not be checked yet: FM did not answer the read of 'GameCurrentManager'. "
        + "It is checked again when the career is loaded or continued.")]
    [InlineData(
        IdentityCreationStatus.Unreadable,
        false,
        null,
        "The new manager could not be checked yet: FM could not be read. It is checked again when the career is loaded or continued.")]
    [InlineData(IdentityCreationStatus.None, true, null, null)]
    [InlineData(IdentityCreationStatus.AwaitingManager, false, "FM has not created the manager yet.", null)]
    public void EveryIdentityOutcome_HasItsOwnWords(
        IdentityCreationStatus status,
        bool originalUnchanged,
        string? error,
        string? expected)
    {
        var outcome = new IdentityCreationOutcome(status, null, null, originalUnchanged, error);

        Assert.Equal(expected, outcome.Describe());
    }

    [Fact]
    public void WhatCouldNotBeRead_IsNeverCalledAFailure()
    {
        var words = new IdentityCreationOutcome(
            IdentityCreationStatus.Unreadable,
            null,
            null,
            false,
            "FM did not answer the read of 'GameCurrentManager'.").Describe();

        Assert.DoesNotContain("failed", words, StringComparison.OrdinalIgnoreCase);
    }
}
