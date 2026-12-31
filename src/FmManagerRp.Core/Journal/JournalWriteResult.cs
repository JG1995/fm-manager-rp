namespace FmManagerRp.Core.Journal;

public sealed record JournalWriteResult(bool Succeeded, string? Error)
{
    public static JournalWriteResult Ok() => new(true, null);

    public static JournalWriteResult Failed(string error) => new(false, error);
}
