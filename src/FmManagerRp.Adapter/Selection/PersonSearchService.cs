using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Core.People;
using FmManagerRp.Core.Selection;

namespace FmManagerRp.Adapter.Selection;

/// <summary>
/// Searches the career's people with FM's own search: the text is written through the property
/// FM's search box is bound to, and the people are taken from the list FM fills. FM does the
/// matching; this reads enough about each person found for the core to judge and describe them.
/// </summary>
/// <remarks>
/// <see cref="Search"/> waits for FM and is called from a worker thread. The watch's callback runs
/// on the game's main thread and only hands the value to the exchange; it never reads. A search
/// that was overtaken ends before its text is written or, once FM has answered the text, before
/// and between the batches that read the people. Between the write and FM's answer it is never
/// abandoned: FM does not say which text an answer is for, so only a text that waited for its own
/// answer leaves the channels to the next one. A text that got no answer and is asked again
/// would meet silence, because FM sends nothing for a text that does not change; FM's search is
/// reset before such a text is written again.
/// </remarks>
internal sealed class PersonSearchService : IPersonSearchPort, IDisposable
{
    /// <summary>The most people taken from one answer. A page is enough to pick from; more is refined by typing.</summary>
    public const int MaxResults = 40;

    private const string NoCareerLoaded =
        "No career is loaded, so FM has nobody to search. Existing people can be selected while the manager "
        + "of a new career is created, after its database has loaded; not in Manager Profiles.";

    private const string Replaced = "The search was replaced by a newer one.";

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(20);

    private readonly IGameInterop _interop;
    private readonly PersonDirectory _directory;
    private readonly Func<TimeSpan> _clock;
    private readonly Action<TimeSpan> _pause;
    private readonly object _gate = new();
    private OpenSearch? _open;

    /// <param name="clock">Elapsed time; a test moves it by hand.</param>
    /// <param name="pause">How the worker waits between two looks at FM's answer.</param>
    public PersonSearchService(
        IGameInterop interop,
        PersonDirectory directory,
        Func<TimeSpan>? clock = null,
        Action<TimeSpan>? pause = null)
    {
        _interop = interop ?? throw new ArgumentNullException(nameof(interop));
        _directory = directory ?? throw new ArgumentNullException(nameof(directory));
        if (clock is null)
        {
            var stopwatch = Stopwatch.StartNew();
            clock = () => stopwatch.Elapsed;
        }

        _clock = clock;
        _pause = pause ?? Thread.Sleep;
    }

    public PersonSearchRead Search(string query, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (cancellation.IsCancellationRequested)
        {
            return PersonSearchRead.Failed(Replaced);
        }

        var game = _interop.ReadGame();
        if (game.Game is null)
        {
            return PersonSearchRead.Failed(game.Error ?? "No game is open in FM.");
        }

        var open = Open(game.Game, out var openError);
        if (open is null)
        {
            return PersonSearchRead.Failed(openError!);
        }

        // FM sends nothing for a text that does not change, so the text it answered last is not
        // asked again. Any other text is written, and what FM held for the last one stands no more.
        var answer = open.LastAnswered is { } last && string.Equals(last.Text, query, StringComparison.Ordinal)
            ? last.Answer
            : Ask(open, query, cancellation);

        if (answer.Items is null)
        {
            if (answer.ChannelFailed)
            {
                // A channel that failed stays failed; the next search opens new ones.
                Close();
            }

            return PersonSearchRead.Failed(answer.Error!);
        }

        // Remembered at once, also for a search nobody waits for any more: this is the text FM
        // holds now, and asking it again would meet silence.
        open.LastAnswered = (query, answer);
        if (cancellation.IsCancellationRequested)
        {
            return PersonSearchRead.Failed(Replaced);
        }

        // FM had more when its list is longer than the page, however many of its rows were copied.
        var page = answer.Items.Take(MaxResults).ToArray();
        var candidates = ReadCandidates(open.Game, page, cancellation);
        return candidates is null
            ? PersonSearchRead.Failed(Replaced)
            : PersonSearchRead.Found(candidates, answer.TotalCount > page.Length);
    }

    /// <summary>Clears FM's search and releases its channels. A later search opens them again.</summary>
    public void Close()
    {
        if (Take() is not { } open)
        {
            return;
        }

        // Best effort: the reset event is what clears FM's search, and the empty text covers a game
        // that ignores the event. Neither may keep the channels from being released.
        Attempt(() => open.Watch.Write((int)SearchChannel.Name, InteropValue.FromString(string.Empty)));
        Attempt(() => _interop.SendEvent(SelectionContract.Search.ResetEvent, open.Search));
        open.Watch.Dispose();
    }

    public void Dispose() => Close();

    private static void Attempt(Action cleanUp)
    {
        try
        {
            cleanUp();
        }
        catch (Exception)
        {
            // The game may be closing; what is left of the search goes with it.
        }
    }

    private OpenSearch? Take()
    {
        lock (_gate)
        {
            var open = _open;
            _open = null;
            open?.MarkClosed();
            return open;
        }
    }

    private OpenSearch? Open(FmReference game, out string? error)
    {
        error = null;
        lock (_gate)
        {
            if (_open is { } current && current.Game.Equals(game))
            {
                return current;
            }
        }

        // What is still open belongs to a game that is gone: its channels are released, and
        // nothing is written or sent to it.
        Take()?.Watch.Dispose();

        var stage = new ReadStage();
        stage.Add(game, SelectionContract.Game.Search);
        var answer = stage.Read(_interop).Of(game, SelectionContract.Game.Search);
        if (LiveValue.Reference(answer) is not { } search)
        {
            error = "FM's search is unavailable: " + LiveValue.Problem(answer, "the search");
            return null;
        }

        // FM names the career's session in its search. Without a loaded career, at the main menu and
        // in Manager Profiles, that session is zero and the search never sends anything.
        if (search.TryGetValue(SelectionContract.Record.SessionKey, out var session) && session == 0)
        {
            error = NoCareerLoaded;
            return null;
        }

        var exchange = new SearchExchange(_clock);
        var watch = _interop.Watch(
            new[]
            {
                new ChannelRequest(search, SelectionContract.Search.Name),
                new ChannelRequest(search, SelectionContract.Search.PersonList),
                new ChannelRequest(search, SelectionContract.Search.SearchIsFinished),
            },
            update => exchange.Report((SearchChannel)update.Index, update.Answer));
        var open = new OpenSearch(game, search, watch, exchange);
        lock (_gate)
        {
            _open = open;
        }

        return open;
    }

    private SearchAnswer Ask(OpenSearch open, string text, CancellationToken cancellation)
    {
        // This text was written last and got no answer, or the answer would be remembered. FM
        // sends nothing for a text that does not change, so writing it again would meet the same
        // silence. Resetting FM's search first makes the write a change again. A reset FM refuses
        // leaves the text in place, and the next retry tries again.
        if (!cancellation.IsCancellationRequested
            && string.Equals(open.WrittenLast, text, StringComparison.Ordinal)
            && _interop.SendEvent(SelectionContract.Search.ResetEvent, open.Search).Succeeded)
        {
            open.WrittenLast = null;
            open.Exchange.StartOver();
        }

        // The first text on newly opened channels waits for what FM says about opening them, and
        // a text after a reset for what FM says about that.
        while (!open.IsClosed && !open.Exchange.HasSettledAfterOpening() && !cancellation.IsCancellationRequested)
        {
            _pause(PollInterval);
        }

        if (cancellation.IsCancellationRequested)
        {
            // A text nobody waits for is not written; the channels stay open for the next one.
            return SearchAnswer.Failed(Replaced);
        }

        // From the write on, the search is waited out even when nobody waits for it any more.
        // What FM still sends for this text would otherwise be the first thing the exchange sees
        // after the next text's write, and be taken for that text's answer. The exchange bounds
        // the wait.
        open.LastAnswered = null;
        open.WrittenLast = text;
        open.Exchange.Begin();
        open.Watch.Write((int)SearchChannel.Name, InteropValue.FromString(text));
        while (true)
        {
            if (open.IsClosed)
            {
                return SearchAnswer.Failed("The search was closed before FM answered.");
            }

            if (open.Exchange.Poll() is { } answer)
            {
                return answer;
            }

            _pause(PollInterval);
        }
    }

    /// <summary>Reads who the rows of a page are, in three batches; null when the search was overtaken between them.</summary>
    private IReadOnlyList<PersonCandidate>? ReadCandidates(
        FmReference game,
        IReadOnlyList<InteropValue> page,
        CancellationToken cancellation)
    {
        var rows = page.Select(item => new Row(LiveValue.Reference(item))).ToArray();

        // Stage A: what each search result says about its person.
        var resultStage = new ReadStage();
        foreach (var row in rows)
        {
            if (row.Result is { } result)
            {
                resultStage.Add(result, SelectionContract.SearchResult.RowData);
                resultStage.Add(result, SelectionContract.SearchResult.LinkedRecord);
                resultStage.Add(result, SelectionContract.SearchResult.Name);
                resultStage.Add(result, SelectionContract.SearchResult.JobString);
                resultStage.Add(result, SelectionContract.SearchResult.Nation);
            }
        }

        var results = resultStage.Read(_interop);
        if (cancellation.IsCancellationRequested)
        {
            return null;
        }

        // Stage B: who each person is.
        var personStage = new ReadStage();
        foreach (var row in rows)
        {
            row.FindPerson(game, results);
            if (row.Person is { } person)
            {
                LivePerson.AskIdentity(personStage, person);
                LivePerson.AskTraits(personStage, person);
                personStage.Add(person, SelectionContract.Person.Club);
            }
        }

        var people = personStage.Read(_interop);
        if (cancellation.IsCancellationRequested)
        {
            return null;
        }

        // Stage C: the names of the nations and clubs they point at.
        var nameStage = new ReadStage();
        foreach (var row in rows)
        {
            row.FindNamed(results, people);
            if (row.Nation is { } nation)
            {
                nameStage.Add(nation, SelectionContract.Named.Name);
            }

            if (row.Club is { } club)
            {
                nameStage.Add(club, SelectionContract.Named.Name);
            }
        }

        var names = nameStage.Read(_interop);
        return rows.Select(row => Candidate(row, results, people, names)).ToArray();
    }

    private PersonCandidate Candidate(Row row, StageAnswers results, StageAnswers people, StageAnswers names)
    {
        if (row.Person is not { } person)
        {
            return PersonCandidate.Unreadable(0, row.Problem!);
        }

        if (!LivePerson.TryReadUid(people, person, out var uid, out var problem))
        {
            return PersonCandidate.Unreadable(0, problem);
        }

        if (!LivePerson.TryReadIdentity(people, person, uid, out var identity, out problem)
            || !LivePerson.TryReadTraits(people, person, out var traits, out problem))
        {
            return PersonCandidate.Unreadable(uid, problem);
        }

        // What only describes the person is optional: without it the row says less, and is still a row.
        var details = new PersonDetails(
            Nationality: NameOf(names, row.Nation),
            Job: NonEmpty(LiveValue.Text(results.Of(row.Result!, SelectionContract.SearchResult.JobString))),
            Club: NameOf(names, row.Club));
        _directory.Remember(uid, person);
        return PersonCandidate.Readable(new PersonSummary(identity, traits, details, row.RecordHint));
    }

    private static string? NameOf(StageAnswers names, FmReference? named) =>
        named is null ? null : NonEmpty(LiveValue.Text(names.Of(named, SelectionContract.Named.Name)));

    private static string? NonEmpty(string? text) => string.IsNullOrEmpty(text) ? null : text;

    /// <summary>The channels of one game's search, and the exchange that reads them.</summary>
    private sealed class OpenSearch
    {
        private volatile bool _closed;

        public OpenSearch(FmReference game, FmReference search, IGameWatch watch, SearchExchange exchange)
        {
            Game = game;
            Search = search;
            Watch = watch;
            Exchange = exchange;
        }

        public FmReference Game { get; }

        public FmReference Search { get; }

        public IGameWatch Watch { get; }

        public SearchExchange Exchange { get; }

        /// <summary>The text FM's search holds: the one written last on these channels; null before the first and after a reset.</summary>
        public string? WrittenLast { get; set; }

        /// <summary>The text written last on these channels and FM's answer to it, once it has answered one.</summary>
        public (string Text, SearchAnswer Answer)? LastAnswered { get; set; }

        public bool IsClosed => _closed;

        public void MarkClosed() => _closed = true;
    }

    /// <summary>One item of FM's people list on its way to becoming a candidate.</summary>
    private sealed class Row
    {
        public Row(FmReference? result)
        {
            Result = result;
            Problem = result is null ? "FM's people list holds an item that is not a search result." : null;
        }

        public FmReference? Result { get; }

        public FmReference? Person { get; private set; }

        public int? RecordHint { get; private set; }

        public FmReference? Nation { get; private set; }

        public FmReference? Club { get; private set; }

        /// <summary>Why the row names no person, when it does not.</summary>
        public string? Problem { get; private set; }

        public void FindPerson(FmReference game, StageAnswers results)
        {
            if (Result is null)
            {
                return;
            }

            // The row's data is the person. Failing that, the record the row links to, and then
            // the row itself, may address the person's record.
            var rowData = results.Of(Result, SelectionContract.SearchResult.RowData);
            var linked = results.Of(Result, SelectionContract.SearchResult.LinkedRecord);
            foreach (var reference in new[] { LiveValue.Reference(rowData), LiveValue.Reference(linked), Result })
            {
                if (reference is not null && PersonDirectory.TryGetPerson(game, reference, out var person, out var hint))
                {
                    Person = person;
                    RecordHint = hint;
                    return;
                }
            }

            var name = LiveValue.Text(results.Of(Result, SelectionContract.SearchResult.Name));
            Problem = "FM's search result"
                + (string.IsNullOrEmpty(name) ? string.Empty : $" '{name}'")
                + $" names no person in '{SelectionContract.SearchResult.RowData}' or '{SelectionContract.SearchResult.LinkedRecord}': "
                + LiveValue.Problem(rowData, "a person");
        }

        public void FindNamed(StageAnswers results, StageAnswers people)
        {
            if (Result is null || Person is null)
            {
                return;
            }

            Nation = LiveValue.Reference(results.Of(Result, SelectionContract.SearchResult.Nation));
            Club = LiveValue.Reference(people.Of(Person, SelectionContract.Person.Club));
        }
    }
}
