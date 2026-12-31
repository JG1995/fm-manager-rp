using System;
using BepInEx.Logging;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.UI;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.Operations;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.UI;

[Collection("SelectionUi")]
public sealed class ManagerCreationUiHostTests
{
    [Fact]
    public void ManagerCreationAction_OpensSelectorAndAppliesConfirmedSelectionWithVisibleStatus()
    {
        using var env = new IdentityCreationEnvironment();
        var ui = new FakeFmUi();
        var host = CreateHost(env, ui);
        using var _ = host;

        host.OnManagerCreationOpened(new object());
        var action = ui.FindButton(ExistingPersonSelector.EntryActionLabel);
        action.Press();
        Assert.NotEmpty(ui.TextFields);

        ui.SetTextField("Åsa");
        ui.SendKey("Return");
        ui.SendKey("Return");

        Assert.Equal(new InteropStringValue("Åsa"), env.Interop.ManagerPersonaMembers["FirstName"]);
        Assert.Equal(new InteropStringValue("Öberg"), env.Interop.ManagerPersonaMembers["SecondName"]);
        Assert.Equal(OperationState.IdentityPending, env.Journal.Read().Record!.State);
        Assert.Equal(1011, env.Journal.Read().Record!.OriginalUid);
        Assert.True(ui.ContainsLabel("Existing person applied: Åsa Öberg"));
    }

    [Fact]
    public void ProcessReplies_ConsumesObservedCommitSignalAndVerifiesManager()
    {
        using var env = new IdentityCreationEnvironment();
        var ui = new FakeFmUi();
        var host = CreateHost(env, ui);
        using var _ = host;
        host.OnProcessReplies(new object());
        Assert.True(env.Creation.Apply(env.Confirm(1001)).Succeeded);
        env.Interop.ObservedCommit = true;

        host.OnProcessReplies(new object());

        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.Equal(2005, env.Journal.Read().Record!.NewManagerUid);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.False(env.Interop.ObservedCommit);
        Assert.True(ui.ContainsLabel("verified with UID 2005"));
    }

    [Fact]
    public void ProcessReplies_WithoutPendingJournal_ClearsStaleObservedCommit()
    {
        using var env = new IdentityCreationEnvironment();
        var ui = new FakeFmUi();
        var host = CreateHost(env, ui);
        using var _ = host;
        host.OnProcessReplies(new object());
        env.Interop.ObservedCommit = true;

        host.OnProcessReplies(new object());

        Assert.False(env.Interop.ObservedCommit);
        Assert.Equal(0, env.Interop.CommitCount);
        env.AssertNoManagerMutation();
    }

    [Fact]
    public void SendEvent_ContinueResumesPendingOperationAndInvalidatesLiveReads()
    {
        using var env = new IdentityCreationEnvironment();
        var ui = new FakeFmUi();
        var host = CreateHost(env, ui);
        using var _ = host;
        host.OnProcessReplies(new object());
        Assert.True(env.Creation.Apply(env.Confirm(1001)).Succeeded);
        env.Interop.SetCreatedManagerUid(2005);
        var invalidationsBefore = env.Interop.InvalidateLiveReadsCount;

        host.OnSendEvent(new object[] { 13u });

        Assert.Equal(OperationState.IdentityVerified, env.Journal.Read().Record!.State);
        Assert.True(env.Interop.InvalidateLiveReadsCount > invalidationsBefore);
        Assert.True(ui.ContainsLabel("verified with UID 2005"));
    }

    [Fact]
    public void Dispose_RemovesActionOverlayAndReleasesActiveHost()
    {
        using var env = new IdentityCreationEnvironment();
        var ui = new FakeFmUi();
        var host = CreateHost(env, ui);
        host.OnManagerCreationOpened(new object());
        host.Dispose();

        Assert.NotEmpty(ui.Removed);
    }

    private static ManagerCreationUiHost CreateHost(IdentityCreationEnvironment env, FakeFmUi ui)
    {
        var log = new ManualLogSource("test");
        var selector = new ExistingPersonSelector(env.Interop, env.Contract, env.Dispatcher, env.Compatibility);
        var host = ManagerCreationUiHost.TryCreate(
            null,
            selector,
            env.Creation,
            env.Journal,
            env.Interop,
            env.Dispatcher,
            log,
            () => ui,
            installHooks: false);
        return Assert.IsType<ManagerCreationUiHost>(host);
    }
}
