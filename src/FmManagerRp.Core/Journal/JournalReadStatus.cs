namespace FmManagerRp.Core.Journal;

public enum JournalReadStatus
{
    Missing = 0,
    Valid = 1,
    Corrupt = 2,
    UnsupportedVersion = 3,
}
