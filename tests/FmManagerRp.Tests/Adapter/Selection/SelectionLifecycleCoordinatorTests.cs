using System.Collections.Generic;
using FmManagerRp.Adapter.Lifecycle;
using FmManagerRp.Core.Creation;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class SelectionLifecycleCoordinatorTests
{
    [Fact]
    public void Apply_ConfirmedSelection_AppliesAndReportsVisibleStatus()
    {
        using var env = new IdentityCreationEnvironment();
        var reports = new List<string>();
        var coordinator = new SelectionLifecycleCoordinator(
            env.Creation,
            env.Journal,
            env.Dispatcher,
            reports.Add);

        var outcome = coordinator.Apply(env.Confirm(1001));

        Assert.Equal(SelectionApplyStatus.Applied, outcome.Status);
        Assert.True(coordinator.HasPendingIdentity);
        Assert.Contains("Álex Sørensen", coordinator.LastStatus, System.StringComparison.Ordinal);
        Assert.Contains(coordinator.LastStatus, reports);
    }

    [Fact]
    public void Complete_PendingAppliedSelection_VerifiesManagerAndReportsOutcome()
    {
        using var env = new IdentityCreationEnvironment();
        var reports = new List<string>();
        var coordinator = new SelectionLifecycleCoordinator(
            env.Creation,
            env.Journal,
            env.Dispatcher,
            reports.Add);
        coordinator.Apply(env.Confirm(1001));

        var outcome = coordinator.Complete();

        Assert.Equal(IdentityCreationStatus.Verified, outcome.Status);
        Assert.Equal(2005, outcome.ManagerUid);
        Assert.Contains("verified", coordinator.LastStatus, System.StringComparison.OrdinalIgnoreCase);
        Assert.False(coordinator.HasPendingIdentity);
    }

    [Fact]
    public void Cancel_PendingAppliedSelection_ReportsCancellation()
    {
        using var env = new IdentityCreationEnvironment();
        var coordinator = new SelectionLifecycleCoordinator(
            env.Creation,
            env.Journal,
            env.Dispatcher);
        coordinator.Apply(env.Confirm(1001));

        var outcome = coordinator.Cancel();

        Assert.True(outcome.Status is IdentityCreationStatus.Cancelled or IdentityCreationStatus.Abandoned);
        Assert.Contains("cancelled", coordinator.LastStatus, System.StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Resume_WithPendingUncreatedOperation_AbandonsAndReports()
    {
        using var env = new IdentityCreationEnvironment();
        var coordinator = new SelectionLifecycleCoordinator(
            env.Creation,
            env.Journal,
            env.Dispatcher);
        coordinator.Apply(env.Confirm(1001));

        var outcome = coordinator.Resume();

        Assert.Equal(IdentityCreationStatus.Abandoned, outcome.Status);
        Assert.False(coordinator.HasPendingIdentity);
        Assert.Contains("cancelled", coordinator.LastStatus, System.StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Apply_UnsupportedRuntime_ReportsFailureWithoutChangingManager()
    {
        using var env = new IdentityCreationEnvironment(
            compatibilityResolver: () => FmManagerRp.Adapter.Selection.SelectionContractResolution.Unsupported(
                new[] { "The existing-person operation is not supported." }));
        var coordinator = new SelectionLifecycleCoordinator(
            env.Creation,
            env.Journal,
            env.Dispatcher);

        var outcome = coordinator.Apply(env.Confirm(1001));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Contains("failed", coordinator.LastStatus, System.StringComparison.OrdinalIgnoreCase);
        env.AssertNoManagerMutation();
    }
}
