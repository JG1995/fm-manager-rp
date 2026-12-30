using System;
using System.Collections.Generic;
using FmManagerRp.Core.People;

namespace FmManagerRp.Adapter.Selection;

public sealed class PersonProfileReader
{
    private readonly ISelectionInterop _interop;
    private readonly SelectionContract _contract;

    public PersonProfileReader(ISelectionInterop interop, SelectionContract contract)
    {
        _interop = interop ?? throw new ArgumentNullException(nameof(interop));
        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
    }

    public SelectionReadResult<PersonRecord> Read(int uid)
    {
        if (_contract.Version != SelectionContractCatalog.CurrentVersion)
        {
            return SelectionResults.Failure<PersonRecord>(
                $"Unsupported selection contract version {_contract.Version}.");
        }

        if (uid <= 0)
        {
            return SelectionResults.Failure<PersonRecord>("The selected person UID must be positive.");
        }

        var layout = _contract.Layout;
        var uidRead = _interop.ReadPersonMember(uid, layout.PersonUidMember);
        if (!uidRead.Succeeded || uidRead.Value is not InteropIntegerValue uidValue)
        {
            return SelectionResults.Failure<PersonRecord>(
                uidRead.Error ?? $"Person {uid} member '{layout.PersonUidMember}' is unavailable.");
        }

        if (uidValue.Value != uid)
        {
            return SelectionResults.Failure<PersonRecord>(
                $"Person {uid} resolved to UID {uidValue.Value}.");
        }

        if (!TryReadString(uid, layout.FirstNameMember, allowNull: false, out var firstName, out var error)
            || !TryReadString(uid, layout.SecondNameMember, allowNull: false, out var secondName, out error)
            || !TryReadString(uid, layout.CommonNameMember, allowNull: true, out var commonName, out error)
            || !TryReadBoolean(uid, layout.GeneratedMember, out var isGenerated, out error)
            || !TryReadBoolean(uid, layout.NewgenMember, out var isNewgen, out error)
            || !TryReadBoolean(uid, layout.HumanManagedMember, out var isHumanManaged, out error)
            || !TryReadBoolean(uid, layout.RetiredMember, out var isRetired, out error))
        {
            return SelectionResults.Failure<PersonRecord>(error!);
        }

        var playing = ReadPlayingHistory(uid, out error);
        if (playing is null)
        {
            return SelectionResults.Failure<PersonRecord>(error!);
        }

        var nonPlaying = ReadNonPlayingHistory(uid, out error);
        if (nonPlaying is null)
        {
            return SelectionResults.Failure<PersonRecord>(error!);
        }

        var identity = new PersonIdentity(uid, firstName!, secondName!, commonName ?? string.Empty);
        var history = new PersonHistory(playing, nonPlaying);
        var traits = new PersonTraits(isGenerated, isNewgen, isHumanManaged, isRetired);
        return SelectionResults.Success(new PersonRecord(identity, history, traits));
    }

    private bool TryReadString(
        int uid,
        string member,
        bool allowNull,
        out string? value,
        out string? error)
    {
        var read = _interop.ReadPersonMember(uid, member);
        if (!read.Succeeded || read.Value is null)
        {
            value = null;
            error = read.Error ?? $"Person {uid} member '{member}' is unavailable.";
            return false;
        }

        if (read.Value is InteropNullValue)
        {
            value = null;
            if (allowNull)
            {
                error = null;
                return true;
            }

            error = $"Person {uid} member '{member}' is missing.";
            return false;
        }

        if (read.Value is not InteropStringValue stringValue)
        {
            value = null;
            error = $"Person {uid} member '{member}' is not text.";
            return false;
        }

        value = stringValue.Value;
        error = null;
        return true;
    }

    private bool TryReadBoolean(int uid, string member, out bool value, out string? error)
    {
        var read = _interop.ReadPersonMember(uid, member);
        if (!read.Succeeded || read.Value is null)
        {
            value = false;
            error = read.Error ?? $"Person {uid} member '{member}' is unavailable.";
            return false;
        }

        if (read.Value is InteropNullValue)
        {
            value = false;
            error = $"Person {uid} member '{member}' is missing.";
            return false;
        }

        if (read.Value is not InteropBooleanValue booleanValue)
        {
            value = false;
            error = $"Person {uid} member '{member}' is not a boolean.";
            return false;
        }

        value = booleanValue.Value;
        error = null;
        return true;
    }

    private IReadOnlyList<PlayingHistoryEntry>? ReadPlayingHistory(int uid, out string? error)
    {
        var layout = _contract.Layout;
        var read = _interop.ReadPersonMember(uid, layout.PlayingHistoryMember);
        if (!read.Succeeded || read.Value is not InteropListValue list)
        {
            error = read.Error ?? $"Person {uid} member '{layout.PlayingHistoryMember}' is unavailable or invalid.";
            return null;
        }

        var entries = new List<PlayingHistoryEntry>(list.Items.Count);
        foreach (var item in list.Items)
        {
            if (item is not InteropRecordValue record)
            {
                error = $"Person {uid} playing history contains a non-record entry.";
                return null;
            }

            if (!TryReadRecordString(record, layout.PlayingHistoryLayout.ClubMember, "playing history", out var club, out error)
                || !TryReadRecordString(record, layout.PlayingHistoryLayout.DivisionMember, "playing history", out var division, out error)
                || !TryReadRecordInteger(record, layout.PlayingHistoryLayout.YearMember, "playing history", out var year, out error)
                || !TryReadRecordInteger(record, layout.PlayingHistoryLayout.AppearancesMember, "playing history", out var appearances, out error)
                || !TryReadRecordInteger(record, layout.PlayingHistoryLayout.GoalsMember, "playing history", out var goals, out error))
            {
                return null;
            }

            if (year < 0 || year > int.MaxValue)
            {
                error = $"Person {uid} playing history member '{layout.PlayingHistoryLayout.YearMember}' is out of range.";
                return null;
            }

            if (appearances < 0 || appearances > int.MaxValue)
            {
                error = $"Person {uid} playing history member '{layout.PlayingHistoryLayout.AppearancesMember}' is out of range.";
                return null;
            }

            if (goals < 0 || goals > int.MaxValue)
            {
                error = $"Person {uid} playing history member '{layout.PlayingHistoryLayout.GoalsMember}' is out of range.";
                return null;
            }

            entries.Add(new PlayingHistoryEntry(
                (int)year,
                club ?? string.Empty,
                division ?? string.Empty,
                (int)appearances,
                (int)goals));
        }

        error = null;
        return entries;
    }

    private IReadOnlyList<NonPlayingHistoryEntry>? ReadNonPlayingHistory(int uid, out string? error)
    {
        var layout = _contract.Layout;
        var read = _interop.ReadPersonMember(uid, layout.NonPlayingHistoryMember);
        if (!read.Succeeded || read.Value is not InteropListValue list)
        {
            error = read.Error ?? $"Person {uid} member '{layout.NonPlayingHistoryMember}' is unavailable or invalid.";
            return null;
        }

        var entries = new List<NonPlayingHistoryEntry>(list.Items.Count);
        foreach (var item in list.Items)
        {
            if (item is not InteropRecordValue record)
            {
                error = $"Person {uid} non-playing history contains a non-record entry.";
                return null;
            }

            if (!TryReadRecordString(record, layout.NonPlayingHistoryLayout.RoleMember, "non-playing history", out var role, out error)
                || !TryReadRecordString(record, layout.NonPlayingHistoryLayout.ClubMember, "non-playing history", out var club, out error)
                || !TryReadRecordInteger(record, layout.NonPlayingHistoryLayout.YearMember, "non-playing history", out var year, out error))
            {
                return null;
            }

            if (year < 0 || year > int.MaxValue)
            {
                error = $"Person {uid} non-playing history member '{layout.NonPlayingHistoryLayout.YearMember}' is out of range.";
                return null;
            }

            entries.Add(new NonPlayingHistoryEntry((int)year, role ?? string.Empty, club ?? string.Empty));
        }

        error = null;
        return entries;
    }

    private static bool TryReadRecordString(
        InteropRecordValue record,
        string member,
        string context,
        out string? value,
        out string? error)
    {
        if (!record.Members.TryGetValue(member, out var raw))
        {
            value = null;
            error = $"{context} is missing member '{member}'.";
            return false;
        }

        if (raw is InteropNullValue)
        {
            value = null;
            error = null;
            return true;
        }

        if (raw is not InteropStringValue stringValue)
        {
            value = null;
            error = $"{context} member '{member}' is not text.";
            return false;
        }

        value = stringValue.Value;
        error = null;
        return true;
    }

    private static bool TryReadRecordInteger(
        InteropRecordValue record,
        string member,
        string context,
        out long value,
        out string? error)
    {
        if (!record.Members.TryGetValue(member, out var raw))
        {
            value = 0;
            error = $"{context} is missing member '{member}'.";
            return false;
        }

        if (raw is not InteropIntegerValue integerValue)
        {
            value = 0;
            error = $"{context} member '{member}' is not an integer.";
            return false;
        }

        value = integerValue.Value;
        error = null;
        return true;
    }
}
