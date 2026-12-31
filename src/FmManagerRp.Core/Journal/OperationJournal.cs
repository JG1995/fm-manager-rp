using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using FmManagerRp.Core.Operations;

namespace FmManagerRp.Core.Journal;

public sealed class OperationJournal
{
    public const int CurrentVersion = 2;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };

    private readonly string _journalPath;
    private readonly string _tempPath;

    public OperationJournal(string journalPath)
    {
        if (string.IsNullOrWhiteSpace(journalPath))
        {
            throw new ArgumentException("A journal path is required.", nameof(journalPath));
        }

        _journalPath = journalPath;
        _tempPath = journalPath + ".tmp";
    }

    public JournalReadResult Read()
    {
        if (!File.Exists(_journalPath))
        {
            return JournalReadResult.Missing();
        }

        try
        {
            var bytes = File.ReadAllBytes(_journalPath);
            var record = JsonSerializer.Deserialize<OperationRecord>(bytes, SerializerOptions);
            if (record is null)
            {
                return JournalReadResult.Corrupt("The journal file is empty.");
            }

            if (record.JournalVersion == 0)
            {
                return JournalReadResult.Corrupt("The journal version is missing.");
            }

            if (record.JournalVersion != CurrentVersion)
            {
                return JournalReadResult.UnsupportedVersion($"Unsupported journal version {record.JournalVersion}.");
            }

            var error = Validate(record);
            return error is null ? JournalReadResult.Valid(record) : JournalReadResult.Corrupt(error);
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return JournalReadResult.Corrupt($"The journal could not be read: {exception.Message}");
        }
    }

    public JournalWriteResult Write(OperationRecord record)
    {
        if (record is null)
        {
            return JournalWriteResult.Failed("A journal record is required.");
        }

        var validationError = Validate(record);
        if (validationError is not null)
        {
            return JournalWriteResult.Failed(validationError);
        }

        try
        {
            var directory = Path.GetDirectoryName(_journalPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var bytes = JsonSerializer.SerializeToUtf8Bytes(record, SerializerOptions);
            using (var stream = new FileStream(_tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            File.Move(_tempPath, _journalPath, overwrite: true);
            return JournalWriteResult.Ok();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            TryDeleteTemp();
            return JournalWriteResult.Failed($"The journal could not be written: {exception.Message}");
        }
    }

    public JournalWriteResult Clear()
    {
        try
        {
            if (File.Exists(_journalPath))
            {
                File.Delete(_journalPath);
            }

            return JournalWriteResult.Ok();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return JournalWriteResult.Failed($"The journal could not be cleared: {exception.Message}");
        }
    }

    private static string? Validate(OperationRecord record)
    {
        if (record.JournalVersion != CurrentVersion)
        {
            return $"Unsupported journal version {record.JournalVersion}.";
        }

        if (string.IsNullOrWhiteSpace(record.GameBuild))
        {
            return "The journal game build is missing.";
        }

        if (record.OriginalUid <= 0)
        {
            return "The journal original UID is invalid.";
        }

        if (!Enum.IsDefined(typeof(OperationState), record.State))
        {
            return "The journal operation state is invalid.";
        }

        if (record.CreatedAtUtc == default || record.UpdatedAtUtc == default)
        {
            return "The journal timestamps are missing.";
        }

        if (record.UpdatedAtUtc < record.CreatedAtUtc)
        {
            return "The journal updated timestamp precedes its creation timestamp.";
        }

        if (record.NewManagerUid.HasValue)
        {
            if (record.NewManagerUid.Value <= 0)
            {
                return "The journal new manager UID is invalid.";
            }

            if (record.NewManagerUid.Value == record.OriginalUid)
            {
                return "The journal new manager UID must differ from the original UID.";
            }
        }

        if (RequiresManagerUid(record.State) && !record.NewManagerUid.HasValue)
        {
            return "The journal new manager UID is required for this operation state.";
        }

        if (record.OriginalRecordHint < 0)
        {
            return "The journal original record hint is invalid.";
        }

        if (record.NewManagerRecordHint < 0)
        {
            return "The journal new manager record hint is invalid.";
        }

        return null;
    }

    private static bool RequiresManagerUid(OperationState state) =>
        state is OperationState.IdentityVerified
            or OperationState.HistoryPending
            or OperationState.HistoryVerified
            or OperationState.HistoryVerificationFailed
            or OperationState.RetirementPending;

    private void TryDeleteTemp()
    {
        try
        {
            if (File.Exists(_tempPath))
            {
                File.Delete(_tempPath);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The temporary file is never authoritative, so a failed cleanup does not change the outcome.
        }
    }
}
