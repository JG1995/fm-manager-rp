using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using FmManagerRp.Adapter.Interop;

namespace FmManagerRp.Adapter.Selection;

/// <summary>
/// Where each person was last seen in this session, by unique id. FM addresses a person by a
/// per-career record index and identifies them by unique id, so a reference found here, or built
/// from a stored index, only says where to look: whoever uses it reads the unique id there first.
/// </summary>
internal sealed class PersonDirectory
{
    private readonly object _gate = new();
    private readonly Dictionary<int, FmReference> _byUid = new();

    /// <summary>True for an index that fits the pair a record is addressed by.</summary>
    public static bool IsRecordHint(int hint) => hint is >= 0 and <= SelectionContract.Record.MaxIndex;

    /// <summary>The person reference for a record index of the game's career.</summary>
    public static FmReference ForRecordHint(FmReference game, int hint)
    {
        ArgumentNullException.ThrowIfNull(game);
        if (!IsRecordHint(hint))
        {
            throw new ArgumentOutOfRangeException(nameof(hint), hint, "A record index does not fit FM's record pair.");
        }

        var pairs = new List<FmReferencePair>(3)
        {
            new(SelectionContract.Record.KindKey, SelectionContract.Record.DatabaseRecordKind),
        };

        // FM's core attaches the session to the references it hands out, and the game's own has it.
        if (game.TryGetValue(SelectionContract.Record.SessionKey, out var session))
        {
            pairs.Add(new FmReferencePair(SelectionContract.Record.SessionKey, session));
        }

        pairs.Add(new FmReferencePair(
            SelectionContract.Record.DatabaseRecordKey,
            (SelectionContract.Record.PersonTable << SelectionContract.Record.TableShift) | hint));
        return new FmReference(SelectionContract.Person.Type, pairs);
    }

    /// <summary>
    /// The record index of a person reference. False for a reference that does not address a
    /// record of the people table.
    /// </summary>
    public static bool TryGetRecordHint(FmReference reference, out int hint)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (reference.TryGetValue(SelectionContract.Record.DatabaseRecordKey, out var packed))
        {
            var record = unchecked((uint)packed);
            if (record >> SelectionContract.Record.TableShift == SelectionContract.Record.PersonTable)
            {
                hint = (int)(record & SelectionContract.Record.MaxIndex);
                return true;
            }
        }

        hint = 0;
        return false;
    }

    /// <summary>
    /// The person a reference stands for. FM's own person reference is taken as FM handed it out;
    /// a reference of another class that addresses a record of the people table becomes the
    /// person reference of that record. False when it addresses no person record.
    /// </summary>
    public static bool TryGetPerson(
        FmReference game,
        FmReference reference,
        [NotNullWhen(true)] out FmReference? person,
        out int recordHint)
    {
        if (!TryGetRecordHint(reference, out recordHint))
        {
            person = null;
            return false;
        }

        person = string.Equals(reference.TypeName, SelectionContract.Person.Type, StringComparison.Ordinal)
            ? reference
            : ForRecordHint(game, recordHint);
        return true;
    }

    public void Remember(int uid, FmReference person)
    {
        ArgumentNullException.ThrowIfNull(person);
        lock (_gate)
        {
            _byUid[uid] = person;
        }
    }

    public bool TryGet(int uid, [NotNullWhen(true)] out FmReference? person)
    {
        lock (_gate)
        {
            return _byUid.TryGetValue(uid, out person);
        }
    }

    /// <summary>Drops an entry that turned out to hold another record.</summary>
    public void Forget(int uid)
    {
        lock (_gate)
        {
            _byUid.Remove(uid);
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _byUid.Clear();
        }
    }
}
