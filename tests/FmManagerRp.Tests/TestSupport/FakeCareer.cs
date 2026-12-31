using System;
using System.Collections.Generic;
using System.Linq;
using FmManagerRp.Adapter.Interop;

namespace FmManagerRp.Tests.TestSupport;

/// <summary>
/// An invented career inside the scripted game: people, the objects they point at, and a search
/// that answers a text as FM's does. Every class and property name used here is FM's own, so a
/// reader that asks for another property gets no answer. The pairs of the references that are not
/// database records are made up; they only tell one object from another.
/// </summary>
internal sealed class FakeCareer
{
    private const int SessionId = 7001;

    private static readonly uint Kind = FourCharacterCode.Of("110 ");
    private static readonly uint Session = FourCharacterCode.Of("Guid");
    private static readonly uint DatabaseRecord = FourCharacterCode.Of("dref");

    private readonly Dictionary<string, Action<FakeGameWatch>> _searchAnswers = new(StringComparer.Ordinal);
    private int _nextJob;

    public FakeCareer()
    {
        Interop.Answer(Game, "Search", InteropValue.FromReference(Search));
        Interop.Answer(Game, "GameCurrentManager", InteropValue.Null);

        // A single-player career, as FM answers for one.
        Interop.Answer(Game, "IsOnlineGame", InteropValue.FromBoolean(false));
        Interop.Answer(Game, "IsFantasyDraftGame", InteropValue.FromBoolean(false));
        Interop.OnWrite = (watch, property, value) =>
        {
            if (property == "Name"
                && value is InteropStringValue text
                && _searchAnswers.TryGetValue(text.Value, out var answer))
            {
                answer(watch);
            }
        };
    }

    public FakeGameInterop Interop { get; } = new();

    public static FmReference Game => FakeGameInterop.DefaultGame;

    public static FmReference Search { get; } = FmReference.Create("FM.UI.SearchReference", (Kind, 98), (Session, SessionId));

    /// <summary>The person reference FM hands out for a record index of this career.</summary>
    public static FmReference PersonAt(int index) => Record("FM.UI.PersonReference", 1, index);

    public static FmReference Record(string typeName, int table, int index) =>
        FmReference.Create(typeName, (Kind, 28), (Session, SessionId), (DatabaseRecord, (table << 24) | index));

    public static InteropRecordValue Row(params (string Member, InteropValue Value)[] members) =>
        new(members.ToDictionary(member => member.Member, member => member.Value, StringComparer.Ordinal));

    public void Set(FmReference target, string property, InteropValue value) => Interop.Answer(target, property, value);

    public void Set(FmReference target, string property, ChannelAnswer answer) => Interop.Answer(target, property, answer);

    public FmReference Nation(int index, string name) => Named("FM.UI.NationReference", 10, index, name);

    public FmReference City(int index, string name) => Named("FM.UI.CityReference", 2, index, name);

    public FmReference Club(int index, string name) => Named("FM.UI.ClubReference", 3, index, name);

    public FmReference Team(int index, string name) => Named("FM.UI.TeamReference", 24, index, name);

    public FmReference Competition(int index, string name) => Named("FM.UI.CompReference", 25, index, name);

    public FmReference Job(string jobString)
    {
        var job = FmReference.Create("FM.UI.JobReference", (Kind, 60), (Session, SessionId), (FourCharacterCode.Of("jobx"), ++_nextJob));
        Interop.Answer(job, "JobString", InteropValue.FromString(jobString));
        return job;
    }

    /// <summary>A real, active person at a record index, with the identity and the flags every read asks for.</summary>
    public FmReference AddPerson(int index, int uid, string name, string surname, FmReference? club = null)
    {
        var person = PersonAt(index);
        Set(person, "UniqueId", InteropValue.FromInteger(uid));
        Set(person, "Name", InteropValue.FromString(name));
        Set(person, "Surname", InteropValue.FromString(surname));
        Set(person, "IsVirtual", InteropValue.FromBoolean(false));
        Set(person, "Regenerated", InteropValue.FromBoolean(false));
        Set(person, "IsHuman", InteropValue.Null);
        Set(person, "IsRetired", InteropValue.FromBoolean(false));
        Set(person, "Club", club is null ? InteropValue.Null : InteropValue.FromReference(club));
        return person;
    }

    /// <summary>The rest of what a profile read asks for, all of it empty until a test fills it in.</summary>
    public void AddEmptyProfile(FmReference person)
    {
        foreach (var property in new[]
        {
            "IsPersonFemale", "DateOfBirth", "NationOfBirth", "Nation", "SecondNationalityReference",
            "CityOfBirth", "JobString", "ContextJob", "CareerStatsPerSeason", "StaffHistory",
        })
        {
            Set(person, property, InteropValue.Null);
        }
    }

    /// <summary>A row of FM's people list that stands for <paramref name="person"/>.</summary>
    public FmReference AddSearchResult(int row, FmReference? person, string? name = null, string? job = null, FmReference? nation = null)
    {
        var result = FmReference.Create("FM.UI.SearchResultReference", (Kind, 99), (Session, SessionId), (FourCharacterCode.Of("srow"), row));
        Set(result, "RowData", person is null ? InteropValue.Null : InteropValue.FromReference(person));
        Set(result, "LinkedRecord", InteropValue.Null);
        Set(result, "Name", name is null ? InteropValue.Null : InteropValue.FromString(name));
        Set(result, "JobString", job is null ? InteropValue.Null : InteropValue.FromString(job));
        Set(result, "Nation", nation is null ? InteropValue.Null : InteropValue.FromReference(nation));
        return result;
    }

    /// <summary>Makes FM answer a search text the usual way: searching, the list, finished.</summary>
    public void SearchFinds(string text, params FmReference[] results) =>
        SearchAnswers(text, new InteropListValue(results.Select(InteropValue.FromReference).ToArray()));

    public void SearchAnswers(string text, InteropValue list) =>
        SearchAnswers(text, watch =>
        {
            watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(false));
            watch.Deliver("PersonList", list);
            watch.Deliver("SearchIsFinished", InteropValue.FromBoolean(true));
        });

    /// <summary>Makes FM react to a search text in a way the test spells out.</summary>
    public void SearchAnswers(string text, Action<FakeGameWatch> answer) => _searchAnswers[text] = answer;

    private FmReference Named(string typeName, int table, int index, string name)
    {
        var reference = Record(typeName, table, index);
        Interop.Answer(reference, "Name", InteropValue.FromString(name));
        return reference;
    }
}
