using FmManagerRp.Core.Operations;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Creation;

/// <summary>
/// The original person of the operation this run applied, as read when the selection was applied,
/// and the live reads that are held against it. Only a capture of this run can say that the
/// original is unchanged, and only an operation with a capture was applied in this run: a journal
/// left by an earlier run has none, and neither has an operation whose manager creation FM aborted.
/// </summary>
internal sealed class CapturedOriginal
{
    private readonly IPersonProfilePort _profiles;
    private PersonRecord? _captured;

    public CapturedOriginal(IPersonProfilePort profiles)
    {
        _profiles = profiles;
    }

    /// <summary>Keeps the original of the operation that was just applied.</summary>
    public void Capture(PersonRecord original) => _captured = original;

    /// <summary>Lets go of the capture: the operation it was made for no longer counts as applied in this run.</summary>
    public void Forget() => _captured = null;

    /// <summary>True when this run applied the operation, which is when its original was captured.</summary>
    public bool WasCapturedFor(OperationRecord record) => CapturedFor(record) is not null;

    /// <summary>The original captured for the operation, or null when this run did not apply it.</summary>
    public PersonRecord? CapturedFor(OperationRecord record) =>
        _captured is not null && _captured.Identity.Uid == record.OriginalUid ? _captured : null;

    /// <summary>Reads the journaled original live. <paramref name="isAbsent"/> is true when the read worked and the career has no such person.</summary>
    public PersonRecord? Read(OperationRecord record, out string error, out bool isAbsent)
    {
        var read = _profiles.ReadPerson(record.OriginalUid, record.OriginalRecordHint);
        isAbsent = read.Succeeded && read.Value is null;
        if (read.Succeeded && read.Value?.Identity is { } identity && identity.Uid == record.OriginalUid)
        {
            error = string.Empty;
            return read.Value;
        }

        error = read.Error ?? (isAbsent
            ? "The original person is not in the loaded career."
            : "The original person could not be read.");
        return null;
    }

    /// <summary>Says whether a live read lost nothing of the captured original; null when none was captured for that person.</summary>
    public bool? IsKeptBy(PersonRecord liveOriginal) =>
        _captured is null || _captured.Identity.Uid != liveOriginal.Identity.Uid
            ? null
            : PersonRecordComparer.KeepsIdentityAndHistoryOf(liveOriginal, _captured);

    /// <summary>True only when the captured original is read back live and has lost nothing.</summary>
    public bool ConfirmUnchanged(OperationRecord record)
    {
        if (!WasCapturedFor(record))
        {
            return false;
        }

        var original = Read(record, out _, out _);
        return original is not null && IsKeptBy(original) == true;
    }
}
