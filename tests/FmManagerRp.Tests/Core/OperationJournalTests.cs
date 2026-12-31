using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.Operations;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class OperationJournalTests : IDisposable
{
    private readonly string _directory;
    private readonly string _journalPath;

    public OperationJournalTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "FmManagerRpTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _journalPath = Path.Combine(_directory, "operation.json");
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Read_WhenMissing_ReturnsMissing()
    {
        var journal = new OperationJournal(_journalPath);

        var result = journal.Read();

        Assert.Equal(JournalReadStatus.Missing, result.Status);
        Assert.Null(result.Record);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Write_ThenRead_RoundTripsAllFields()
    {
        var journal = new OperationJournal(_journalPath);
        var record = Record(OperationState.IdentityVerified, newManagerUid: 200, outcome: "Verified — José");
        var clockRecord = record with
        {
            CreatedAtUtc = record.CreatedAtUtc.AddMinutes(-5),
            UpdatedAtUtc = record.CreatedAtUtc,
            OriginalRecordHint = 48211,
            NewManagerRecordHint = 509585,
        };

        Assert.True(journal.Write(clockRecord).Succeeded);
        var result = journal.Read();

        Assert.Equal(JournalReadStatus.Valid, result.Status);
        Assert.Equal(clockRecord, result.Record);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Write_IsMinimalAndOmitsNullOptionalFields()
    {
        var journal = new OperationJournal(_journalPath);
        var record = Record(OperationState.IdentityPending, newManagerUid: null, outcome: null);

        Assert.True(journal.Write(record).Succeeded);
        using var document = JsonDocument.Parse(File.ReadAllText(_journalPath));
        var properties = document.RootElement.EnumerateObject().Select(property => property.Name).ToArray();
        var allowed = new[]
        {
            "version", "gameBuild", "originalUid", "newManagerUid", "state",
            "createdAtUtc", "updatedAtUtc", "outcome", "originalRecordHint", "newManagerRecordHint",
        };

        Assert.All(properties, name => Assert.Contains(name, allowed));
        Assert.DoesNotContain("newManagerUid", properties);
        Assert.DoesNotContain("outcome", properties);
        Assert.DoesNotContain("originalRecordHint", properties);
        Assert.DoesNotContain("newManagerRecordHint", properties);
        Assert.Equal(OperationJournal.CurrentVersion, document.RootElement.GetProperty("version").GetInt32());
        Assert.DoesNotContain(properties, name => name.Contains("history", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("IdentityPending", document.RootElement.GetProperty("state").GetString());
    }

    [Fact]
    public void Write_DoesNotLeaveTempFileBehind()
    {
        var journal = new OperationJournal(_journalPath);

        Assert.True(journal.Write(Record(OperationState.IdentityPending)).Succeeded);

        Assert.False(File.Exists(_journalPath + ".tmp"));
    }

    [Fact]
    public void Write_WhenTempPathIsBlocked_LeavesExistingJournalIntact()
    {
        var journal = new OperationJournal(_journalPath);
        var first = Record(OperationState.IdentityPending);
        Assert.True(journal.Write(first).Succeeded);
        Directory.CreateDirectory(_journalPath + ".tmp");

        var result = journal.Write(Record(OperationState.IdentityVerified, newManagerUid: 200));

        Assert.False(result.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
        var read = journal.Read();
        Assert.Equal(JournalReadStatus.Valid, read.Status);
        Assert.Equal(first, read.Record);

        Directory.Delete(_journalPath + ".tmp");
    }

    [Fact]
    public void Write_RejectsInvalidRecordWithoutTouchingExistingJournal()
    {
        var journal = new OperationJournal(_journalPath);
        var first = Record(OperationState.IdentityPending);
        Assert.True(journal.Write(first).Succeeded);

        var invalid = first with { GameBuild = string.Empty };
        var result = journal.Write(invalid);

        Assert.False(result.Succeeded);
        Assert.Equal(first, journal.Read().Record);
    }

    [Fact]
    public void Write_RejectsRecordWithEqualUids()
    {
        var journal = new OperationJournal(_journalPath);
        var invalid = Record(OperationState.IdentityVerified, newManagerUid: 100);

        var result = journal.Write(invalid);

        Assert.False(result.Succeeded);
        Assert.Equal(JournalReadStatus.Missing, journal.Read().Status);
    }

    [Fact]
    public void Write_StoresRecordHintsUnderTheirOwnNames()
    {
        var journal = new OperationJournal(_journalPath);
        var record = Record(OperationState.IdentityVerified, newManagerUid: 200) with
        {
            OriginalRecordHint = 0,
            NewManagerRecordHint = 77,
        };

        Assert.True(journal.Write(record).Succeeded);
        using var document = JsonDocument.Parse(File.ReadAllText(_journalPath));

        Assert.Equal(0, document.RootElement.GetProperty("originalRecordHint").GetInt32());
        Assert.Equal(77, document.RootElement.GetProperty("newManagerRecordHint").GetInt32());
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(null, -1)]
    public void Write_RejectsNegativeRecordHint(int? originalRecordHint, int? newManagerRecordHint)
    {
        var journal = new OperationJournal(_journalPath);
        var invalid = Record(OperationState.IdentityVerified, newManagerUid: 200) with
        {
            OriginalRecordHint = originalRecordHint,
            NewManagerRecordHint = newManagerRecordHint,
        };

        var result = journal.Write(invalid);

        Assert.False(result.Succeeded);
        Assert.Contains("record hint", result.Error, StringComparison.Ordinal);
        Assert.Equal(JournalReadStatus.Missing, journal.Read().Status);
    }

    [Fact]
    public void Read_WhenRecordHintIsNegative_ReturnsCorruptWithoutRecord()
    {
        var json = JsonSerializer.Serialize(Record(OperationState.IdentityPending) with { OriginalRecordHint = 12 });
        File.WriteAllText(
            _journalPath,
            json.Replace("\"originalRecordHint\":12", "\"originalRecordHint\":-12", StringComparison.Ordinal));
        var journal = new OperationJournal(_journalPath);

        var result = journal.Read();

        Assert.Equal(JournalReadStatus.Corrupt, result.Status);
        Assert.Null(result.Record);
    }

    [Theory]
    [InlineData("{\"version\":2,\"gameBuild\":\"27.1\"")]
    [InlineData("not json")]
    [InlineData("{}")]
    public void Read_WhenCorruptOrIncomplete_ReturnsCorruptWithoutRecord(string contents)
    {
        File.WriteAllText(_journalPath, contents);
        var journal = new OperationJournal(_journalPath);

        var result = journal.Read();

        Assert.Equal(JournalReadStatus.Corrupt, result.Status);
        Assert.Null(result.Record);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(999)]
    public void Read_WhenVersionIsNotCurrent_ReturnsUnsupportedVersion(int version)
    {
        var record = Record(OperationState.IdentityPending);
        var json = JsonSerializer.Serialize(record);
        var unsupported = json.Replace("\"version\":2", $"\"version\":{version}", StringComparison.Ordinal);
        Assert.NotEqual(json, unsupported);
        File.WriteAllText(_journalPath, unsupported);
        var journal = new OperationJournal(_journalPath);

        var result = journal.Read();

        Assert.Equal(JournalReadStatus.UnsupportedVersion, result.Status);
        Assert.Null(result.Record);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public void Read_JournalWrittenByVersionOne_IsUnsupportedRatherThanGuessed()
    {
        File.WriteAllText(
            _journalPath,
            "{\"version\":1,\"gameBuild\":\"27.1\",\"originalUid\":100,\"state\":\"IdentityPending\","
            + "\"createdAtUtc\":\"2026-12-30T12:00:00+00:00\",\"updatedAtUtc\":\"2026-12-30T12:00:00+00:00\"}");
        var journal = new OperationJournal(_journalPath);

        var result = journal.Read();

        Assert.Equal(JournalReadStatus.UnsupportedVersion, result.Status);
        Assert.Null(result.Record);
    }

    [Fact]
    public void Read_IgnoresStaleTempFile()
    {
        var journal = new OperationJournal(_journalPath);
        var record = Record(OperationState.IdentityPending);
        Assert.True(journal.Write(record).Succeeded);
        File.WriteAllText(_journalPath + ".tmp", "partial garbage");

        var result = journal.Read();

        Assert.Equal(JournalReadStatus.Valid, result.Status);
        Assert.Equal(record, result.Record);
    }

    [Fact]
    public void Clear_RemovesJournal()
    {
        var journal = new OperationJournal(_journalPath);
        Assert.True(journal.Write(Record(OperationState.IdentityPending)).Succeeded);

        var result = journal.Clear();

        Assert.True(result.Succeeded);
        Assert.Equal(JournalReadStatus.Missing, journal.Read().Status);
        Assert.True(journal.Clear().Succeeded);
    }

    private static OperationRecord Record(
        OperationState state,
        int? newManagerUid = null,
        string? outcome = null)
    {
        var created = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        return new OperationRecord(
            OperationJournal.CurrentVersion,
            "27.1",
            100,
            newManagerUid,
            state,
            created,
            created,
            outcome);
    }
}
