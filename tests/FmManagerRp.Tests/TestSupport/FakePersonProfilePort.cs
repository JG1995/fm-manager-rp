using System.Collections.Generic;
using System.Globalization;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.People;

namespace FmManagerRp.Tests.TestSupport;

/// <summary>The people of one career, held in memory in place of the running game.</summary>
internal sealed class FakePersonProfilePort : IPersonProfilePort
{
    private readonly Dictionary<int, PersonRecord> _people = new();

    /// <summary>When set, every read fails with this error, as when FM does not answer.</summary>
    public string? ReadFailure { get; set; }

    public List<(int Uid, int? RecordHint)> Reads { get; } = new();

    public void Put(PersonRecord person) => _people[person.Identity.Uid] = person;

    public void Remove(int uid) => _people.Remove(uid);

    public CreationReadResult<PersonRecord> ReadPerson(int uid, int? recordHint)
    {
        Reads.Add((uid, recordHint));
        if (ReadFailure is not null)
        {
            return CreationReadResult.Failure<PersonRecord>(ReadFailure);
        }

        return _people.TryGetValue(uid, out var person)
            ? CreationReadResult.Success(person)
            : CreationReadResult.NotFound<PersonRecord>(
                "Person " + uid.ToString(CultureInfo.InvariantCulture) + " is not in this career.");
    }
}
