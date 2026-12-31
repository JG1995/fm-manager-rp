using System.Collections.Generic;
using FmManagerRp.Adapter.Interop;

namespace FmManagerRp.Adapter.Selection;

/// <summary>
/// What a person's live read keeps for filling FM's manager-creation fields: the values that go
/// into FM's own controls as FM gave them. The core never sees these; it works with plain text.
/// </summary>
/// <param name="Uid">The person's unique id.</param>
/// <param name="IsFemale">FM's own flag, or null when it could not be read.</param>
/// <param name="DateOfBirth">The date as the adapter read it; its type name says whether FM's date control takes it.</param>
/// <param name="DateOfBirthNative">FM's own copy of that date, handed back to FM unchanged.</param>
internal sealed record PersonaSource(int Uid, bool? IsFemale, InteropValue? DateOfBirth, object? DateOfBirthNative);

/// <summary>The persona sources of the people read in this session, by unique id.</summary>
internal sealed class PersonaSourceCache
{
    private readonly object _gate = new();
    private readonly Dictionary<int, PersonaSource> _byUid = new();

    public void Remember(PersonaSource source)
    {
        lock (_gate)
        {
            _byUid[source.Uid] = source;
        }
    }

    public PersonaSource? TryGet(int uid)
    {
        lock (_gate)
        {
            return _byUid.TryGetValue(uid, out var source) ? source : null;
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
