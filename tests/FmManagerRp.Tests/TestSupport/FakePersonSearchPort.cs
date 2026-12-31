using System;
using System.Collections.Generic;
using System.Linq;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Tests.TestSupport;

/// <summary>FM's person search, held in memory: each query answers the people a test gave it.</summary>
internal sealed class FakePersonSearchPort : IPersonSearchPort, IDisposable
{
    private readonly Dictionary<string, PersonSearchRead> _answers = new(StringComparer.Ordinal);

    public List<string> Queries { get; } = new();

    /// <summary>Runs while a search is being read, so a test can act as the user does meanwhile.</summary>
    public Action<string>? DuringSearch { get; set; }

    public bool Disposed { get; private set; }

    public void Answer(string query, params PersonRecord[] people) =>
        Answer(query, truncated: false, people);

    public void Answer(string query, bool truncated, params PersonRecord[] people) =>
        _answers[query] = PersonSearchRead.Found(
            people.Select(person => PersonCandidate.Readable(TestPeople.SummaryOf(person))).ToArray(),
            truncated);

    /// <summary>Answers a query with rows as the live search supplies them, readable or not.</summary>
    public void AnswerRows(string query, params PersonCandidate[] rows) =>
        _answers[query] = PersonSearchRead.Found(rows, truncated: false);

    public void Fail(string query, string error) => _answers[query] = PersonSearchRead.Failed(error);

    public PersonSearchRead Search(string query)
    {
        Queries.Add(query);
        DuringSearch?.Invoke(query);
        return _answers.TryGetValue(query, out var answer)
            ? answer
            : PersonSearchRead.Found(Array.Empty<PersonCandidate>(), truncated: false);
    }

    public void Dispose() => Disposed = true;
}
