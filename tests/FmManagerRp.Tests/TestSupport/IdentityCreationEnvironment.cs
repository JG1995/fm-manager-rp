using System;
using System.Collections.Generic;
using System.IO;
using FmManagerRp.Adapter.Creation;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Compatibility;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;
using Xunit;

namespace FmManagerRp.Tests.TestSupport;

internal sealed class IdentityCreationEnvironment : IDisposable
{
    private readonly string _directory;
    private readonly Dictionary<string, InteropValue> _managerPersonaBefore;

    public IdentityCreationEnvironment(
        string fixture = "search-candidates.json",
        SelectionContract? contract = null,
        Func<SelectionContractResolution>? compatibilityResolver = null)
    {
        _directory = Path.Combine(Path.GetTempPath(), "FmManagerRpTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        Interop = SelectionFixtures.Load(fixture);
        Contract = contract ?? SelectionContractCatalog.Current;
        Dispatcher = new MainThreadDispatcher();
        JournalPath = Path.Combine(_directory, "operation.json");
        Journal = new OperationJournal(JournalPath);
        Compatibility = compatibilityResolver is null
            ? new SelectionCompatibility(new DelegateSelectionRuntimeProbe(
                () => SelectionContractResolution.Supported(Contract)))
            : new SelectionCompatibility(new DelegateSelectionRuntimeProbe(compatibilityResolver));
        Creation = IdentityCreationComposition.Create(
            Interop,
            Contract,
            Journal,
            Dispatcher,
            compatibility: Compatibility);
        _managerPersonaBefore = new Dictionary<string, InteropValue>(
            Interop.ManagerPersonaMembers,
            StringComparer.Ordinal);
    }

    public SyntheticSelectionInterop Interop { get; }

    public SelectionContract Contract { get; }

    public MainThreadDispatcher Dispatcher { get; }

    public string JournalPath { get; }

    public OperationJournal Journal { get; }

    public SelectionCompatibility Compatibility { get; }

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

    public ExistingPersonIdentityCreation CreateService() =>
        IdentityCreationComposition.Create(
            Interop,
            Contract,
            Journal,
            Dispatcher,
            compatibility: Compatibility);

    public void BlockJournalTempPath() => Directory.CreateDirectory(JournalPath + ".tmp");

    public void UnblockJournalTempPath()
    {
        if (Directory.Exists(JournalPath + ".tmp"))
        {
            Directory.Delete(JournalPath + ".tmp");
        }
    }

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
