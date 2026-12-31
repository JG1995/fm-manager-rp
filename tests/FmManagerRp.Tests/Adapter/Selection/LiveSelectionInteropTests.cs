using System;
using System.Collections.Generic;
using BepInEx.Logging;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class LiveSelectionInteropTests
{
    private static readonly SelectionContract Contract = SelectionContractCatalog.Current;

    [Fact]
    public void Reads_AreMarshalledThroughDispatcherAndReturnPortValues()
    {
        var port = new FakePort();
        var dispatcher = new RecordingDispatcher();
        var interop = Create(port, dispatcher);

        Assert.Equal(InteropValue.FromInteger(3), interop.ReadSearchMember("PersonListCount").Value);
        Assert.Equal(InteropValue.FromString("Álex"), interop.ReadPersonMember(1001, "Name").Value);
        Assert.Equal(InteropValue.FromString("Sørensen"), interop.ReadManagerPersonaMember("SecondName").Value);
        Assert.Equal(InteropValue.FromInteger(501), interop.ReadCreatedManagerUid().Value);
        Assert.Contains("Search:PersonListCount", port.Calls);
        Assert.Contains("Person:1001:Name", port.Calls);
        Assert.Contains("Persona:SecondName", port.Calls);
        Assert.Contains("CreatedUid", port.Calls);
        Assert.Equal(4, dispatcher.InvokeCount);
    }

    [Fact]
    public void WritesAndCommit_AreMarshalledThroughDispatcher()
    {
        var port = new FakePort();
        var dispatcher = new RecordingDispatcher();
        var interop = Create(port, dispatcher);

        Assert.True(interop.WriteManagerPersonaMember("FirstName", InteropValue.FromString("Álex")).Succeeded);
        Assert.True(interop.CommitManagerCreation().Succeeded);
        Assert.Contains("Write:FirstName=Álex", port.Calls);
        Assert.Contains("Commit", port.Calls);
        Assert.Equal(2, dispatcher.InvokeCount);
    }

    [Fact]
    public void MissingPort_FailsClosedWithVisibleError()
    {
        var dispatcher = new RecordingDispatcher();
        var interop = Create(null, dispatcher);

        var read = interop.ReadSearchMember("PersonList");
        var action = interop.CommitManagerCreation();

        Assert.False(read.Succeeded);
        Assert.Contains("unavailable", read.Error, StringComparison.OrdinalIgnoreCase);
        Assert.False(action.Succeeded);
        Assert.Contains("unavailable", action.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PortException_FailsClosedWithVisibleError()
    {
        var port = new FakePort { Throw = true };
        var interop = Create(port, new RecordingDispatcher());

        var read = interop.ReadPersonMember(1001, "Name");
        var action = interop.WriteManagerPersonaMember("FirstName", InteropValue.FromString("Álex"));

        Assert.False(read.Succeeded);
        Assert.Contains("failed", read.Error, StringComparison.OrdinalIgnoreCase);
        Assert.False(action.Succeeded);
        Assert.Contains("failed", action.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Port_IsResolvedOnce()
    {
        var port = new FakePort();
        var calls = 0;
        var interop = new LiveSelectionInterop(
            Contract,
            new RecordingDispatcher(),
            new ManualLogSource("test"),
            () =>
            {
                calls++;
                return port;
            });

        interop.ReadCreatedManagerUid();
        interop.ReadCreatedManagerUid();

        Assert.Equal(1, calls);
    }

    private static LiveSelectionInterop Create(FakePort? port, RecordingDispatcher dispatcher) =>
        new(Contract, dispatcher, new ManualLogSource("test"), () => port);

    [Fact]
    public void LifecycleSignals_AreMarshalledThroughDispatcherAndDisposeReleasesPort()
    {
        var port = new FakePort { ObservedCommit = true };
        var dispatcher = new RecordingDispatcher();
        var interop = Create(port, dispatcher);

        interop.Initialize();
        Assert.True(interop.HasObservedCommit());
        interop.ResetCommitObservation();
        Assert.False(interop.HasObservedCommit());
        interop.InvalidateLiveReads();
        Assert.Contains("InvalidateLiveReads", port.Calls);
        Assert.Contains("ResetCommitObservation", port.Calls);

        interop.Dispose();
        Assert.True(port.Disposed);
        Assert.False(interop.HasObservedCommit());
    }

    private sealed class FakePort : IFmSelectionPort, IDisposable
    {
        public List<string> Calls { get; } = new();
        public bool Throw { get; set; }
        public bool Disposed { get; private set; }

        public InteropReadResult ReadSearchMember(string member)
        {
            ThrowIfNeeded();
            Calls.Add($"Search:{member}");
            return member == "PersonListCount"
                ? InteropReadResult.Success(InteropValue.FromInteger(3))
                : InteropReadResult.Success(InteropValue.Null);
        }

        public InteropReadResult ReadPersonMember(int uid, string member)
        {
            ThrowIfNeeded();
            Calls.Add($"Person:{uid}:{member}");
            return member == "Name"
                ? InteropReadResult.Success(InteropValue.FromString("Álex"))
                : InteropReadResult.Success(InteropValue.Null);
        }

        public InteropReadResult ReadManagerPersonaMember(string member)
        {
            ThrowIfNeeded();
            Calls.Add($"Persona:{member}");
            return member switch
            {
                "SecondName" => InteropReadResult.Success(InteropValue.FromString("Sørensen")),
                "UID" => InteropReadResult.Success(InteropValue.FromInteger(501)),
                _ => InteropReadResult.Success(InteropValue.Null),
            };
        }

        public InteropReadResult ReadCreatedManagerUid()
        {
            ThrowIfNeeded();
            Calls.Add("CreatedUid");
            return InteropReadResult.Success(InteropValue.FromInteger(501));
        }

        public InteropActionResult WriteManagerPersonaMember(string member, InteropValue value)
        {
            ThrowIfNeeded();
            Calls.Add($"Write:{member}={((InteropStringValue)value).Value}");
            return InteropActionResult.Ok();
        }

        public InteropCommitResult CommitManagerCreation()
        {
            ThrowIfNeeded();
            Calls.Add("Commit");
            return InteropCommitResult.Committed();
        }

        public void InvalidateLiveReads()
        {
            ThrowIfNeeded();
            Calls.Add("InvalidateLiveReads");
        }

        public bool HasObservedCommit()
        {
            ThrowIfNeeded();
            Calls.Add("HasObservedCommit");
            return ObservedCommit;
        }

        public bool ObservedCommit { get; set; }

        public void ResetCommitObservation()
        {
            ThrowIfNeeded();
            Calls.Add("ResetCommitObservation");
            ObservedCommit = false;
        }

        public void Dispose() => Disposed = true;

        private void ThrowIfNeeded()
        {
            if (Throw)
            {
                throw new InvalidOperationException("FM call failed.");
            }
        }
    }

    private sealed class RecordingDispatcher : IMainThreadDispatcher
    {
        public bool IsMainThread => true;
        public int InvokeCount { get; private set; }

        public void Post(Action action) => action();

        public T Invoke<T>(Func<T> callback)
        {
            InvokeCount++;
            return callback();
        }
    }
}
