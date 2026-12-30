using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using FmManagerRp.Adapter.Creation;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.Operations;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Creation;

public sealed class SelectionApplierTests
{
    [Fact]
    public void Apply_ConfirmedSelection_PrepopulatesPersonaAndJournalsOriginalBeforeFinalization()
    {
        using var env = new ApplierEnvironment();
        var selected = env.ReadPerson(1001);
        JournalReadResult? journalAtWrite = null;
        env.Interop.OnInteropCall = name =>
        {
            if (journalAtWrite is null && name.StartsWith("WriteManagerPersona:", StringComparison.Ordinal))
            {
                journalAtWrite = env.Journal.Read();
            }
        };

        var outcome = env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(selected));

        Assert.Equal(SelectionApplyStatus.Applied, outcome.Status);
        Assert.True(outcome.Succeeded);
        Assert.Null(outcome.Error);
        Assert.Equal(new ManagerPersona("Álex", "Sørensen"), outcome.Persona);
        Assert.NotNull(outcome.Operation);
        Assert.Equal(OperationState.IdentityPending, outcome.Operation.State);
        Assert.Equal(1001, outcome.Operation.OriginalUid);
        Assert.Equal(SelectionContractCatalog.CurrentGameBuild, outcome.Operation.GameBuild);
        Assert.Null(outcome.Operation.NewManagerUid);
        var journal = env.Journal.Read();
        Assert.Equal(JournalReadStatus.Valid, journal.Status);
        Assert.Equal(outcome.Operation, journal.Record);
        Assert.Equal(new InteropStringValue("Álex"), env.Interop.ManagerPersonaMembers["FirstName"]);
        Assert.Equal(new InteropStringValue("Sørensen"), env.Interop.ManagerPersonaMembers["SecondName"]);
        Assert.Equal(new InteropIntegerValue(501), env.Interop.ManagerPersonaMembers["UID"]);
        Assert.Equal(2, env.Interop.PersonaWriteCount);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.NotNull(journalAtWrite);
        Assert.Equal(JournalReadStatus.Valid, journalAtWrite.Status);
        Assert.Equal(OperationState.IdentityPending, journalAtWrite.Record!.State);
        Assert.True(PersonRecordComparer.AreEquivalent(selected, env.ReadPerson(1001)));
    }

    [Fact]
    public void Apply_AfterSelectorConfirmation_PrepopulatesManagerCreationAndJournalsSelectedPerson()
    {
        using var env = new ApplierEnvironment();
        var selector = new ExistingPersonSelector(env.Interop, env.Contract, env.Dispatcher);
        var view = new RecordingView();
        var controller = selector.Open(view);
        controller.SetSearchText("Åsa");
        controller.HandleKey(SelectorInputKey.Enter);
        controller.HandleKey(SelectorInputKey.Enter);
        Assert.True(view.Result!.Confirmed);
        Assert.Equal(0, env.Interop.PersonaWriteCount);

        var outcome = env.Creation.Apply(view.Result);

        Assert.True(outcome.Succeeded);
        Assert.Equal(new InteropStringValue("Åsa"), env.Interop.ManagerPersonaMembers["FirstName"]);
        Assert.Equal(new InteropStringValue("Öberg"), env.Interop.ManagerPersonaMembers["SecondName"]);
        Assert.Equal(1011, env.Journal.Read().Record!.OriginalUid);
        Assert.Equal(OperationState.IdentityPending, env.Journal.Read().Record!.State);
        Assert.Equal(0, env.Interop.CommitCount);
    }

    [Fact]
    public void Apply_LeavesManagerCreationFieldsEditableAndPreservesUserEditsAndFmValidation()
    {
        using var env = new ApplierEnvironment();
        var outcome = env.Creation.Apply(env.Confirm(1002));

        Assert.True(outcome.Succeeded);
        Assert.Equal(new InteropStringValue("Mia"), env.Interop.ManagerPersonaMembers["FirstName"]);
        Assert.Equal(new InteropStringValue("O'Neil"), env.Interop.ManagerPersonaMembers["SecondName"]);
        Assert.Equal(2, env.Interop.PersonaWriteCount);
        Assert.Equal(0, env.Interop.CommitCount);

        env.Interop.ManagerPersonaMembers["FirstName"] = InteropValue.FromString("User Edited");
        env.Interop.ManagerPersonaMembers["SecondName"] = InteropValue.FromString(string.Empty);
        Assert.Equal(2, env.Interop.PersonaWriteCount);
        Assert.Equal(new InteropStringValue("User Edited"), env.Interop.ManagerPersonaMembers["FirstName"]);

        env.Interop.CommitShouldFail = true;
        env.Interop.CommitFailure = "First name is required.";
        var commit = new ManagerCreationWriter(env.Interop, env.Contract).CommitCreation();

        Assert.False(commit.Succeeded);
        Assert.Equal("First name is required.", commit.Error);
        Assert.Equal(new InteropStringValue("User Edited"), env.Interop.ManagerPersonaMembers["FirstName"]);
        Assert.Equal(new InteropStringValue(string.Empty), env.Interop.ManagerPersonaMembers["SecondName"]);
        Assert.Equal(OperationState.IdentityPending, env.Journal.Read().Record!.State);
    }

    [Fact]
    public void Apply_WritesOnlySupportedPersonaFieldsAndLeavesHistoryAndTraitsAlone()
    {
        using var env = new ApplierEnvironment();
        var selected = env.ReadPerson(1007);
        var calls = new List<string>();
        env.Interop.OnInteropCall = calls.Add;

        var outcome = env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(selected));

        Assert.True(outcome.Succeeded);
        var writes = calls.Where(call => call.StartsWith("WriteManagerPersona:", StringComparison.Ordinal)).ToArray();
        Assert.Equal(
            new[] { "WriteManagerPersona:FirstName", "WriteManagerPersona:SecondName" },
            writes);
        Assert.Equal(2, env.Interop.PersonaWriteCount);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.Equal(new InteropIntegerValue(501), env.Interop.ManagerPersonaMembers["UID"]);
        Assert.False(env.Interop.ManagerPersonaMembers.ContainsKey("PlayingHistory"));
        Assert.False(env.Interop.ManagerPersonaMembers.ContainsKey("NonPlayingHistory"));
        Assert.True(PersonRecordComparer.AreEquivalent(selected, env.ReadPerson(1007)));
    }

    [Theory]
    [InlineData(1003, "若林", "蓮")]
    [InlineData(1007, "Retired", "Real")]
    [InlineData(1011, "Åsa", "Öberg")]
    public void Apply_UnicodeNamesAndHistoryText_PreservesValuesWithoutLossyConversion(
        int uid,
        string firstName,
        string secondName)
    {
        using var env = new ApplierEnvironment();
        var selected = env.ReadPerson(uid);

        var outcome = env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(selected));

        Assert.True(outcome.Succeeded);
        Assert.Equal(new InteropStringValue(firstName), env.Interop.ManagerPersonaMembers["FirstName"]);
        Assert.Equal(new InteropStringValue(secondName), env.Interop.ManagerPersonaMembers["SecondName"]);
        var originalAfter = env.ReadPerson(uid);
        Assert.True(PersonRecordComparer.AreEquivalent(selected, originalAfter));
        Assert.Equal(selected.Identity, originalAfter.Identity);
        if (uid == 1007)
        {
            Assert.Equal("Fútbol Ñandú", originalAfter.History!.Playing[0].Club);
            Assert.Equal("Liga Única", originalAfter.History.Playing[0].Division);
        }
    }

    [Fact]
    public void Apply_UnconfirmedOrMissingSelection_RejectedWithoutChanges()
    {
        using var env = new ApplierEnvironment();

        var cancelled = env.Creation.Apply(ExistingPersonSelectionResult.Cancelled());
        var malformed = env.Creation.Apply(new ExistingPersonSelectionResult(true, null));

        Assert.Equal(SelectionApplyStatus.Rejected, cancelled.Status);
        Assert.False(cancelled.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(cancelled.Error));
        Assert.Null(cancelled.Persona);
        Assert.Null(cancelled.Operation);
        Assert.Equal(SelectionApplyStatus.Rejected, malformed.Status);
        env.AssertNoManagerMutation();
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
    }

    [Fact]
    public void Apply_StaleSelection_RejectedBeforeJournalAndMutation()
    {
        using var env = new ApplierEnvironment();
        var selected = env.ReadPerson(1001);
        env.Interop.People.Remove(1001);

        var outcome = env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(selected));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Contains("live new-career source", outcome.Error, StringComparison.OrdinalIgnoreCase);
        env.AssertNoManagerMutation();
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
    }

    [Fact]
    public void Apply_ChangedSelection_RejectedBeforeJournalAndMutation()
    {
        using var env = new ApplierEnvironment();
        var selected = env.ReadPerson(1001);
        env.Interop.People[1001]["SecondName"] = InteropValue.FromString("Changed");

        var outcome = env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(selected));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Contains("changed", outcome.Error, StringComparison.OrdinalIgnoreCase);
        env.AssertNoManagerMutation();
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
    }

    [Fact]
    public void Apply_IneligibleSelection_RejectedBeforeJournalAndMutation()
    {
        using var env = new ApplierEnvironment();
        var selected = env.ReadPerson(1004);

        var outcome = env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(selected));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Contains("generated", outcome.Error, StringComparison.OrdinalIgnoreCase);
        env.AssertNoManagerMutation();
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
    }

    [Fact]
    public void Apply_UnsupportedContractVersion_RejectedBeforeMutation()
    {
        using var env = new ApplierEnvironment(
            contract: SelectionContractCatalog.Current with { Version = 999 });
        var selected = env.ReadPerson(1001);

        var outcome = env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(selected));

        Assert.Equal(SelectionApplyStatus.Rejected, outcome.Status);
        Assert.Contains("version", outcome.Error, StringComparison.OrdinalIgnoreCase);
        env.AssertNoManagerMutation();
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
    }

    [Fact]
    public void Apply_JournalWriteFailure_DoesNotChangeManagerFieldsOrFinalize()
    {
        using var env = new ApplierEnvironment();
        var selected = env.ReadPerson(1001);
        env.BlockJournalTempPath();

        var outcome = env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(selected));

        Assert.Equal(SelectionApplyStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
        Assert.Null(outcome.Persona);
        Assert.Null(outcome.Operation);
        Assert.Equal(0, env.Interop.PersonaWriteCount);
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
        env.AssertNoManagerMutation();
        Assert.True(PersonRecordComparer.AreEquivalent(selected, env.ReadPerson(1001)));
    }

    [Fact]
    public void Apply_PersonaWriteFailure_DoesNotFinalizeAndClearsJournal()
    {
        using var env = new ApplierEnvironment();
        var selected = env.ReadPerson(1001);
        env.Interop.PersonaWriteShouldFail = true;

        var outcome = env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(selected));

        Assert.Equal(SelectionApplyStatus.Failed, outcome.Status);
        Assert.False(outcome.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
        Assert.Equal(0, env.Interop.CommitCount);
        Assert.Equal(JournalReadStatus.Missing, env.Journal.Read().Status);
        Assert.Equal(OperationState.Abandoned, outcome.Operation!.State);
        env.AssertManagerPersonaUnchanged();
        Assert.True(PersonRecordComparer.AreEquivalent(selected, env.ReadPerson(1001)));
    }

    [Fact]
    public void Apply_FromWorkerThread_DispatchesEveryInteropCallToMainThread()
    {
        using var env = new ApplierEnvironment();
        var selected = env.ReadPerson(1001);
        var offMainThreadCalls = new List<string>();
        env.Interop.OnInteropCall = name =>
        {
            if (!env.Dispatcher.IsMainThread)
            {
                offMainThreadCalls.Add(name);
            }
        };
        SelectionApplyOutcome? outcome = null;
        Exception? error = null;
        var worker = new Thread(() =>
        {
            try
            {
                outcome = env.Creation.Apply(ExistingPersonSelectionResult.ConfirmedSelection(selected));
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
        Assert.True(outcome!.Succeeded);
        Assert.Empty(offMainThreadCalls);
    }

    private sealed class ApplierEnvironment : IDisposable
    {
        private readonly string _directory;
        private readonly Dictionary<string, InteropValue> _managerPersonaBefore;

        public ApplierEnvironment(
            string fixture = "search-candidates.json",
            SelectionContract? contract = null)
        {
            _directory = Path.Combine(Path.GetTempPath(), "FmManagerRpTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            Interop = SelectionFixtures.Load(fixture);
            Contract = contract ?? SelectionContractCatalog.Current;
            Dispatcher = new MainThreadDispatcher();
            JournalPath = Path.Combine(_directory, "operation.json");
            Journal = new OperationJournal(JournalPath);
            Creation = new ExistingPersonIdentityCreation(Interop, Contract, Journal, Dispatcher);
            _managerPersonaBefore = new Dictionary<string, InteropValue>(
                Interop.ManagerPersonaMembers,
                StringComparer.Ordinal);
        }

        public SyntheticSelectionInterop Interop { get; }

        public SelectionContract Contract { get; }

        public MainThreadDispatcher Dispatcher { get; }

        public string JournalPath { get; }

        public OperationJournal Journal { get; }

        public ExistingPersonIdentityCreation Creation { get; }

        public PersonRecord ReadPerson(int uid)
        {
            var result = new PersonProfileReader(Interop, SelectionContractCatalog.Current).Read(uid);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(result.Error);
            }

            return result.Value!;
        }

        public ExistingPersonSelectionResult Confirm(int uid) =>
            ExistingPersonSelectionResult.ConfirmedSelection(ReadPerson(uid));

        public void BlockJournalTempPath() => Directory.CreateDirectory(JournalPath + ".tmp");

        public void AssertNoManagerMutation()
        {
            Assert.Equal(0, Interop.PersonaWriteCount);
            Assert.Equal(0, Interop.CommitCount);
            AssertManagerPersonaUnchanged();
        }

        public void AssertManagerPersonaUnchanged()
        {
            Assert.Equal(_managerPersonaBefore.Count, Interop.ManagerPersonaMembers.Count);
            foreach (var pair in _managerPersonaBefore)
            {
                Assert.Equal(pair.Value, Interop.ManagerPersonaMembers[pair.Key]);
            }
        }

        public void Dispose()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
    }

    private sealed class RecordingView : IExistingPersonSelectorView
    {
        public ExistingPersonSelectionResult? Result { get; private set; }

        public void Render(SelectorSnapshot snapshot)
        {
        }

        public void Close(ExistingPersonSelectionResult result) => Result = result;
    }
}
