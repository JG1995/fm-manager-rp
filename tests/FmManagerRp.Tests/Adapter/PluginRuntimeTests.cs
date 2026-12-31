using System;
using System.IO;
using BepInEx.Logging;
using FmManagerRp.Adapter;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter;

[CollectionDefinition("SelectionUi", DisableParallelization = true)]
public sealed class SelectionUiGroup
{
}

[Collection("SelectionUi")]
public sealed class PluginRuntimeTests
{
    [Fact]
    public void Create_ComposesRuntimeAndDisposeReleasesHostPortAndHooks()
    {
        var directory = Path.Combine(Path.GetTempPath(), "FmManagerRpTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var log = new ManualLogSource("test");
            var ui = new FakeFmUi();
            var port = new DisposablePort();
            var factoryCalls = 0;
            var runtime = PluginRuntime.Create(
                directory,
                log,
                (contract, dispatcher, _) => new LiveSelectionInterop(
                    contract,
                    dispatcher,
                    log,
                    () =>
                    {
                        factoryCalls++;
                        return port;
                    }),
                () => ui,
                installHooks: false);

            Assert.Same(SelectionContractCatalog.Current, runtime.Contract);
            Assert.NotNull(runtime.Dispatcher);
            Assert.Same(SelectionCompatibility.CurrentRuntime, runtime.Compatibility);
            Assert.Equal(Path.Combine(directory, "FmManagerRp", "identity-operation.json"), runtime.JournalPath);
            Assert.Equal(ExistingPersonSelector.EntryActionLabel, runtime.Selector.ActionLabel);
            Assert.NotNull(runtime.Creation);
            var uiHost = Assert.IsType<FmManagerRp.Adapter.UI.ManagerCreationUiHost>(runtime.UiHost);
            Assert.Equal(1, factoryCalls);

            uiHost.OnManagerCreationOpened(new object());
            runtime.Dispose();

            Assert.True(runtime.Disposed);
            Assert.True(port.Disposed);
            Assert.NotEmpty(ui.Removed);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void Plugin_Dispose_DisposesAttachedRuntime()
    {
        var directory = Path.Combine(Path.GetTempPath(), "FmManagerRpTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var log = new ManualLogSource("test");
            var runtime = PluginRuntime.Create(directory, log, null, () => new FakeFmUi(), installHooks: false);
            PluginRuntime? attached = runtime;

            Plugin.DisposeRuntime(ref attached);

            Assert.True(runtime.Disposed);
            Assert.Null(attached);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private sealed class DisposablePort : IFmSelectionPort, IDisposable
    {
        public bool Disposed { get; private set; }

        public InteropReadResult ReadSearchMember(string member) =>
            InteropReadResult.Failure("unavailable");

        public InteropReadResult ReadPersonMember(int uid, string member) =>
            InteropReadResult.Failure("unavailable");

        public InteropReadResult ReadManagerPersonaMember(string member) =>
            InteropReadResult.Failure("unavailable");

        public InteropReadResult ReadCreatedManagerUid() =>
            InteropReadResult.Failure("unavailable");

        public InteropActionResult WriteManagerPersonaMember(string member, InteropValue value) =>
            InteropActionResult.Failure("unavailable");

        public InteropCommitResult CommitManagerCreation() =>
            InteropCommitResult.Rejected("unavailable");

        public void InvalidateLiveReads()
        {
        }

        public bool HasObservedCommit() => false;

        public void ResetCommitObservation()
        {
        }

        public void Dispose() => Disposed = true;
    }
}
