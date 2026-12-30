using FmManagerRp.Core.Operations;

namespace FmManagerRp.Core.Journal;

public sealed record JournalReadResult(JournalReadStatus Status, OperationRecord? Record, string? Error)
{
    public static JournalReadResult Missing() => new(JournalReadStatus.Missing, null, null);

    public static JournalReadResult Valid(OperationRecord record) => new(JournalReadStatus.Valid, record, null);

    public static JournalReadResult Corrupt(string error) => new(JournalReadStatus.Corrupt, null, error);

    public static JournalReadResult UnsupportedVersion(string error) =>
        new(JournalReadStatus.UnsupportedVersion, null, error);
}
