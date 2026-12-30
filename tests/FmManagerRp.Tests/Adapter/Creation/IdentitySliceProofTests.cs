using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using FmManagerRp.Adapter.Creation;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.Operations;
using FmManagerRp.Core.People;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Creation;

public sealed class IdentitySliceProofTests
{
    private const int OriginalUid = IdentitySliceProof.HardCodedOriginalUid;
    private const int CreatedManagerUid = 2003;

    [Fact]
    public void RunHardCoded_ConfirmedCreation_CreatesVerifiedManagerAndJournals()
    {
        using var env = ProofEnvironment.Create("identity-slice.json");
        var originalBefore = env.ReadOriginal(OriginalUid);

        var outcome = env.Proof.RunHardCoded(() => true);

        Assert.Equal(IdentitySliceStatus.Completed, outcome.Status);
        Assert.Null(outcome.Error);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(CreatedManagerUid, outcome.ManagerUid);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.Equal(new InteropStringValue("若林"), env.Interop.ManagerPersonaMembers["FirstName"]);
        Assert.Equal(new InteropStringValue("蓮"), env.Interop.ManagerPersonaMembers["SecondName"]);

        var journal = env.Journal.Read();
        Assert.Equal(JournalReadStatus.Valid, journal.Status);
        Assert.Equal(OperationState.IdentityVerified, journal.Record!.State);
        Assert.Equal(OriginalUid, journal.Record.OriginalUid);
        Assert.Equal(CreatedManagerUid, journal.Record.NewManagerUid);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadOriginal(OriginalUid)));
    }

    [Fact]
    public void Run_CancelledCreation_AbandonsJournalWithoutChangingOriginal()
    {
        using var env = ProofEnvironment.Create("identity-slice.json");
        var originalBefore = env.ReadOriginal(OriginalUid);

        var outcome = env.Proof.RunHardCoded(() => false);

        Assert.Equal(IdentitySliceStatus.Cancelled, outcome.Status);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Null(outcome.ManagerUid);
        Assert.Equal(OperationState.Abandoned, outcome.Record!.State);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadOriginal(OriginalUid)));
    }

    [Fact]
    public void VerifyAfterReload_AfterSaveReload_PreservesManagerAndJournal()
    {
        using var env = ProofEnvironment.Create("identity-slice.json");
        var originalBefore = env.ReadOriginal(OriginalUid);
        Assert.Equal(IdentitySliceStatus.Completed, env.Proof.RunHardCoded(() => true).Status);

        var reloaded = new IdentitySliceProof(
            env.Interop,
            env.Contract,
            new OperationJournal(env.JournalPath),
            new MainThreadDispatcher());

        var outcome = reloaded.VerifyAfterReload(OriginalUid, originalBefore);

        Assert.Equal(IdentitySliceStatus.Completed, outcome.Status);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(CreatedManagerUid, outcome.ManagerUid);
        Assert.Equal(OperationState.IdentityVerified, outcome.Record!.State);
        Assert.Equal(CreatedManagerUid, outcome.Record.NewManagerUid);
        Assert.Equal(JournalReadStatus.Valid, env.Journal.Read().Status);
    }

    [Fact]
    public void VerifyAfterReload_ChangedOriginal_FailsClosed()
    {
        using var env = ProofEnvironment.Create("identity-slice.json");
        var originalBefore = env.ReadOriginal(OriginalUid);
        Assert.Equal(IdentitySliceStatus.Completed, env.Proof.RunHardCoded(() => true).Status);
        env.Interop.People[OriginalUid]["SecondName"] = InteropValue.FromString("Changed");

        var outcome = env.Proof.VerifyAfterReload(OriginalUid, originalBefore);

        Assert.Equal(IdentitySliceStatus.Failed, outcome.Status);
        Assert.False(outcome.OriginalUnchanged);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
    }

    [Fact]
    public void VerifyAfterReload_MissingJournal_FailsClosed()
    {
        using var env = ProofEnvironment.Create("identity-slice.json");
        var original = env.ReadOriginal(OriginalUid);

        var outcome = env.Proof.VerifyAfterReload(OriginalUid, original);

        Assert.Equal(IdentitySliceStatus.Failed, outcome.Status);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
    }

    [Fact]
    public void Run_MissingOriginal_FailsBeforeJournalAndFinalization()
    {
        using var env = ProofEnvironment.Create("identity-slice.json");
        var originalBefore = env.ReadOriginal(OriginalUid);

        var outcome = env.Proof.Run(9999, () => true);

        Assert.Equal(IdentitySliceStatus.Failed, outcome.Status);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
        Assert.Equal(0, env.Interop.PersonaWriteCount);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadOriginal(OriginalUid)));
    }

    [Fact]
    public void Run_JournalWriteFailure_DoesNotApplyOrFinalize()
    {
        using var env = ProofEnvironment.Create("identity-slice.json");
        var originalBefore = env.ReadOriginal(OriginalUid);
        env.BlockJournalTempPath();
        var confirmed = false;

        var outcome = env.Proof.RunHardCoded(() =>
        {
            confirmed = true;
            return true;
        });

        Assert.Equal(IdentitySliceStatus.Failed, outcome.Status);
        Assert.False(confirmed);
        Assert.Equal(0, env.Interop.PersonaWriteCount);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadOriginal(OriginalUid)));
    }

    [Fact]
    public void Run_PersonaWriteFailure_DoesNotFinalizeAndClearsJournal()
    {
        using var env = ProofEnvironment.Create("identity-slice.json");
        env.Interop.PersonaWriteShouldFail = true;

        var outcome = env.Proof.RunHardCoded(() => true);

        Assert.Equal(IdentitySliceStatus.Failed, outcome.Status);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
    }

    [Fact]
    public void Run_CommitRejected_DoesNotReportCompletionAndClearsJournal()
    {
        using var env = ProofEnvironment.Create("identity-slice.json");
        var originalBefore = env.ReadOriginal(OriginalUid);
        env.Interop.CommitShouldFail = true;

        var outcome = env.Proof.RunHardCoded(() => true);

        Assert.Equal(IdentitySliceStatus.Failed, outcome.Status);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Null(outcome.ManagerUid);
        Assert.Equal(1, env.Interop.CommitCount);
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadOriginal(OriginalUid)));
    }

    [Fact]
    public void Run_ManagerUidEqualToOriginal_MarksIdentityFailed()
    {
        using var env = ProofEnvironment.Create("identity-slice.json");
        env.Interop.PendingManagerUid = OriginalUid;

        var outcome = env.Proof.RunHardCoded(() => true);

        Assert.Equal(IdentitySliceStatus.Failed, outcome.Status);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Null(outcome.ManagerUid);
        Assert.Equal(OperationState.IdentityVerificationFailed, outcome.Record!.State);
        Assert.Null(outcome.Record.NewManagerUid);
        Assert.Equal(OperationState.IdentityVerificationFailed, env.Journal.Read().Record!.State);
    }

    [Fact]
    public void Run_ManagerPersonaMismatch_MarksIdentityFailed()
    {
        using var env = ProofEnvironment.Create("identity-slice.json");
        var originalBefore = env.ReadOriginal(OriginalUid);

        var outcome = env.Proof.RunHardCoded(() =>
        {
            env.Interop.ManagerPersonaMembers["FirstName"] = InteropValue.FromString("Wrong");
            return true;
        });

        Assert.Equal(IdentitySliceStatus.Failed, outcome.Status);
        Assert.True(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.IdentityVerificationFailed, outcome.Record!.State);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Record.Outcome));
        Assert.Equal(OperationState.IdentityVerificationFailed, env.Journal.Read().Record!.State);
        Assert.True(PersonRecordComparer.AreEquivalent(originalBefore, env.ReadOriginal(OriginalUid)));
    }

    [Fact]
    public void Run_OriginalChangedDuringCreation_FailsClosed()
    {
        using var env = ProofEnvironment.Create("identity-slice.json");

        var outcome = env.Proof.RunHardCoded(() =>
        {
            env.Interop.People[OriginalUid]["FirstName"] = InteropValue.FromString("Changed");
            return true;
        });

        Assert.Equal(IdentitySliceStatus.Failed, outcome.Status);
        Assert.False(outcome.OriginalUnchanged);
        Assert.Equal(OperationState.IdentityVerificationFailed, outcome.Record!.State);
        Assert.Equal(OperationState.IdentityVerificationFailed, env.Journal.Read().Record!.State);
    }

    [Fact]
    public void Run_UnsupportedContractVersion_FailsBeforeMutation()
    {
        using var env = ProofEnvironment.Create(
            "identity-slice.json",
            SelectionContractCatalog.Current with { Version = 999 });

        var outcome = env.Proof.RunHardCoded(() => true);

        Assert.Equal(IdentitySliceStatus.Failed, outcome.Status);
        Assert.Contains("version", outcome.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, env.Interop.PersonaWriteCount);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
    }

    [Fact]
    public void Run_FromWorkerThread_DispatchesEveryInteropCallToMainThread()
    {
        using var env = ProofEnvironment.Create("identity-slice.json");
        var calls = new List<string>();
        var offMainThreadCalls = new List<string>();
        env.Interop.OnInteropCall = name =>
        {
            calls.Add(name);
            if (!env.Dispatcher.IsMainThread)
            {
                offMainThreadCalls.Add(name);
            }
        };
        IdentitySliceOutcome? outcome = null;
        Exception? error = null;
        var worker = new Thread(() =>
        {
            try
            {
                outcome = env.Proof.RunHardCoded(() => true);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        worker.Start();
        var pumpUntil = DateTime.UtcNow.AddSeconds(5);
        while (worker.IsAlive && DateTime.UtcNow < pumpUntil)
        {
            env.Dispatcher.Pump();
            Thread.Sleep(1);
        }

        worker.Join(TimeSpan.FromSeconds(1));

        Assert.Null(error);
        Assert.False(worker.IsAlive);
        Assert.Equal(IdentitySliceStatus.Completed, outcome!.Status);
        Assert.NotEmpty(calls);
        Assert.Empty(offMainThreadCalls);
    }

    private sealed class ProofEnvironment : IDisposable
    {
        private readonly string _directory;

        private ProofEnvironment(
            string directory,
            SyntheticSelectionInterop interop,
            SelectionContract contract,
            OperationJournal journal,
            MainThreadDispatcher dispatcher)
        {
            _directory = directory;
            Interop = interop;
            Contract = contract;
            Journal = journal;
            Dispatcher = dispatcher;
            JournalPath = Path.Combine(directory, "operation.json");
            Proof = new IdentitySliceProof(interop, contract, journal, dispatcher);
        }

        public SyntheticSelectionInterop Interop { get; }

        public SelectionContract Contract { get; }

        public OperationJournal Journal { get; }

        public MainThreadDispatcher Dispatcher { get; }

        public string JournalPath { get; }

        public IdentitySliceProof Proof { get; }

        public static ProofEnvironment Create(string fixture, SelectionContract? contract = null)
        {
            var directory = Path.Combine(Path.GetTempPath(), "FmManagerRpTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            return new ProofEnvironment(
                directory,
                SelectionFixtures.Load(fixture),
                contract ?? SelectionContractCatalog.Current,
                new OperationJournal(Path.Combine(directory, "operation.json")),
                new MainThreadDispatcher());
        }

        public PersonRecord ReadOriginal(int uid)
        {
            var result = new PersonProfileReader(Interop, Contract).Read(uid);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(result.Error);
            }

            return result.Value!;
        }

        public void BlockJournalTempPath() => Directory.CreateDirectory(JournalPath + ".tmp");

        public void Dispose()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
    }
}
