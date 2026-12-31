using System;
using System.IO;
using FmManagerRp.Core.Journal;

namespace FmManagerRp.Tests.TestSupport;

/// <summary>An operation journal in a folder of its own, removed again when the test is over.</summary>
internal sealed class TemporaryJournal : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "FmManagerRpTests", Guid.NewGuid().ToString("N"));

    public TemporaryJournal()
    {
        Directory.CreateDirectory(_directory);
        FilePath = Path.Combine(_directory, "identity-operation.json");
        Journal = new OperationJournal(FilePath);
    }

    public string FilePath { get; }

    public OperationJournal Journal { get; }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
