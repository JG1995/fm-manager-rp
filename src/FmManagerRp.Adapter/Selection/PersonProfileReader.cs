using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.People;

namespace FmManagerRp.Adapter.Selection;

/// <summary>
/// Reads one person from the running career: identity, eligibility flags, the details the preview
/// shows, and the playing and non-playing history. The person is looked for where the directory
/// last saw them and at the record index the caller kept, and is only ever taken when the unique
/// id read there is the one asked for.
/// </summary>
/// <remarks>
/// Three answers are kept apart. A person is read; the career holds no such person at the places
/// known ("not found"); or FM could not be read, which says nothing about the career and is never
/// reported as "not found". The same holds for every name the record shows: a club, division or
/// job FM has no name for is blank, and one whose name FM did not answer makes the read fail.
/// </remarks>
internal sealed class PersonProfileReader : IPersonProfilePort
{
    private readonly IGameInterop _interop;
    private readonly PersonDirectory _directory;
    private readonly PersonaSourceCache _personaSources;
    private readonly IReadOnlyList<string> _traceProbes;

    /// <param name="traceProbes">
    /// Properties of the person to ask besides the ones the record is built from. Their answers are
    /// never looked at: asking is what puts them into the interop trace.
    /// </param>
    public PersonProfileReader(
        IGameInterop interop,
        PersonDirectory directory,
        PersonaSourceCache personaSources,
        IReadOnlyList<string>? traceProbes = null)
    {
        _interop = interop ?? throw new ArgumentNullException(nameof(interop));
        _directory = directory ?? throw new ArgumentNullException(nameof(directory));
        _personaSources = personaSources ?? throw new ArgumentNullException(nameof(personaSources));
        _traceProbes = traceProbes ?? Array.Empty<string>();
    }

    public CreationReadResult<PersonRecord> ReadPerson(int uid, int? recordHint)
    {
        var game = _interop.ReadGame();
        if (game.Game is null)
        {
            return CreationReadResult.Failure<PersonRecord>(game.Error ?? "No game is open in FM.");
        }

        var notFound = $"Person {Text(uid)} does not resolve in the live career.";
        foreach (var (person, fromDirectory) in PlacesToLook(game.Game, uid, recordHint))
        {
            var profile = AskProfile(person).Read(_interop);
            if (LiveValue.IsEmpty(profile.Of(person, SelectionContract.Person.UniqueId)))
            {
                // No record at that place.
                Forget(uid, fromDirectory);
                continue;
            }

            if (!LivePerson.TryReadUid(profile, person, out var found, out var problem))
            {
                return Unreadable(uid, problem);
            }

            if (found != uid)
            {
                notFound = $"Person {Text(uid)} resolved to another record.";
                Forget(uid, fromDirectory);
                continue;
            }

            return ReadRecord(uid, person, profile);
        }

        return CreationReadResult.NotFound<PersonRecord>(notFound);
    }

    // A place that holds another record is no proof that the person is gone while another place
    // is still known, so the record index is tried after a directory entry that went stale.
    private IEnumerable<(FmReference Person, bool FromDirectory)> PlacesToLook(FmReference game, int uid, int? recordHint)
    {
        if (_directory.TryGet(uid, out var remembered))
        {
            yield return (remembered, true);
        }

        if (recordHint is { } hint && PersonDirectory.IsRecordHint(hint))
        {
            var hinted = PersonDirectory.ForRecordHint(game, hint);
            if (!hinted.Equals(remembered))
            {
                yield return (hinted, false);
            }
        }
    }

    private void Forget(int uid, bool fromDirectory)
    {
        if (fromDirectory)
        {
            _directory.Forget(uid);
        }
    }

    private ReadStage AskProfile(FmReference person)
    {
        var stage = new ReadStage();
        LivePerson.AskIdentity(stage, person);
        LivePerson.AskTraits(stage, person);
        stage.Add(person, SelectionContract.Person.IsPersonFemale);

        // FM's own copy of the date goes back into FM's date control unchanged.
        stage.Add(person, SelectionContract.Person.DateOfBirth, keepNative: true);
        stage.Add(person, SelectionContract.Person.Nation);
        stage.Add(person, SelectionContract.Person.SecondNationalityReference);
        stage.Add(person, SelectionContract.Person.CityOfBirth);
        stage.Add(person, SelectionContract.Person.Club);
        stage.Add(person, SelectionContract.Person.JobString);
        stage.Add(person, SelectionContract.Person.ContextJob);
        stage.Add(person, SelectionContract.Person.CareerStatsPerSeason);
        stage.Add(person, SelectionContract.Person.StaffHistory);
        foreach (var probe in _traceProbes)
        {
            stage.Add(person, probe);
        }

        return stage;
    }

    private CreationReadResult<PersonRecord> ReadRecord(int uid, FmReference person, StageAnswers profile)
    {
        if (!LivePerson.TryReadIdentity(profile, person, uid, out var identity, out var problem)
            || !LivePerson.TryReadTraits(profile, person, out var traits, out problem))
        {
            return Unreadable(uid, problem);
        }

        if (!PersonHistoryRows.TryReadPlaying(
                profile.Of(person, SelectionContract.Person.CareerStatsPerSeason),
                out var playing,
                out problem))
        {
            return UnreadableHistory(uid, "playing", SelectionContract.Person.CareerStatsPerSeason, problem);
        }

        if (!PersonHistoryRows.TryReadNonPlaying(
                profile.Of(person, SelectionContract.Person.StaffHistory),
                out var nonPlaying,
                out problem))
        {
            return UnreadableHistory(uid, "non-playing", SelectionContract.Person.StaffHistory, problem);
        }

        var pointers = new ProfilePointers(person, profile);
        var names = new NameAnswers(AskNames(pointers, playing, nonPlaying).Read(_interop));
        var playingEntries = playing.Select(row => new PlayingHistoryEntry(
            row.Season,
            names.NameOf(row.Team) ?? NonEmpty(row.RowName) ?? string.Empty,
            names.NameOf(row.Division) ?? string.Empty,
            row.Appearances,
            row.Goals)).ToArray();
        if (names.Problem is not null)
        {
            return UnreadableHistory(uid, "playing", SelectionContract.Person.CareerStatsPerSeason, names.Problem);
        }

        var nonPlayingEntries = nonPlaying.Select(row => new NonPlayingHistoryEntry(
            row.Period,
            NonEmpty(row.JobText) ?? names.JobOf(row.Job) ?? string.Empty,
            names.NameOf(row.Team) ?? string.Empty)).ToArray();
        if (names.Problem is not null)
        {
            return UnreadableHistory(uid, "non-playing", SelectionContract.Person.StaffHistory, names.Problem);
        }

        var details = ReadDetails(pointers, names);
        if (names.Problem is not null)
        {
            return Unreadable(uid, names.Problem);
        }

        var record = new PersonRecord(
            identity,
            new PersonHistory(playingEntries, nonPlayingEntries),
            traits,
            details,
            PersonDirectory.TryGetRecordHint(person, out var recordHint) ? recordHint : null);

        _directory.Remember(uid, person);
        _personaSources.Remember(new PersonaSource(
            uid,
            LiveValue.ValueOf(pointers.DateOfBirth),
            pointers.DateOfBirth.Native));
        return CreationReadResult.Success(record);
    }

    // The second batch: the name of every object the first one pointed at, each asked for once.
    private static ReadStage AskNames(
        ProfilePointers pointers,
        IReadOnlyList<PlayingHistoryRow> playing,
        IReadOnlyList<NonPlayingHistoryRow> nonPlaying)
    {
        var stage = new ReadStage();
        var named = new[] { pointers.Nation, pointers.SecondNation, pointers.CityOfBirth, pointers.Club }
            .Concat(playing.SelectMany(row => new[] { row.Team, row.Division }))
            .Concat(nonPlaying.Select(row => row.Team));
        foreach (var reference in named)
        {
            if (reference is not null)
            {
                stage.Add(reference, SelectionContract.Named.Name);
            }
        }

        // The person's own job text comes first; the job object is asked only when there is none.
        var jobs = nonPlaying.Select(row => row.Job).Append(pointers.JobText is null ? pointers.Job : null);
        foreach (var job in jobs)
        {
            if (job is not null)
            {
                stage.Add(job, SelectionContract.Job.JobString);
            }
        }

        return stage;
    }

    // Details only describe the person: one FM does not point at, or has no name for, is null and
    // never an error. One it points at and did not name is recorded as the names' problem.
    private static PersonDetails ReadDetails(ProfilePointers pointers, NameAnswers names) =>
        new(
            DateOfBirth: NonEmpty(LiveValue.DisplayText(LiveValue.ValueOf(pointers.DateOfBirth))),
            Nationality: names.NameOf(pointers.Nation),
            SecondNationality: names.NameOf(pointers.SecondNation),
            CityOfBirth: names.NameOf(pointers.CityOfBirth),
            IsFemale: LiveValue.Boolean(pointers.IsFemale),
            Job: pointers.JobText ?? names.JobOf(pointers.Job),
            Club: names.NameOf(pointers.Club));

    private static string? NonEmpty(string? text) => string.IsNullOrEmpty(text) ? null : text;

    private static CreationReadResult<PersonRecord> Unreadable(int uid, string problem) =>
        CreationReadResult.Failure<PersonRecord>($"Person {Text(uid)} could not be read. {problem}");

    private static CreationReadResult<PersonRecord> UnreadableHistory(int uid, string history, string member, string problem) =>
        CreationReadResult.Failure<PersonRecord>(
            $"The {history} history of person {Text(uid)} ('{member}') could not be read: {problem}");

    private static string Text(int uid) => uid.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The names the second batch read. A name FM holds none of is null. A name FM did not answer,
    /// or answered with something that is no text, is unknown, not empty: the first such name is
    /// kept as <see cref="Problem"/>, and the record that asked for it must not be used.
    /// </summary>
    private sealed class NameAnswers
    {
        private readonly StageAnswers _answers;

        public NameAnswers(StageAnswers answers)
        {
            _answers = answers;
        }

        /// <summary>Why a name is unknown, for the first one that is; null while every name asked for was read.</summary>
        public string? Problem { get; private set; }

        public string? NameOf(FmReference? named) => TextOf(named, SelectionContract.Named.Name);

        public string? JobOf(FmReference? job) => TextOf(job, SelectionContract.Job.JobString);

        private string? TextOf(FmReference? target, string property)
        {
            if (target is null)
            {
                return null;
            }

            var answer = _answers.Of(target, property);
            if (LiveValue.IsEmpty(answer))
            {
                return null;
            }

            if (LiveValue.Text(answer) is { } text)
            {
                return NonEmpty(text);
            }

            Problem ??= $"'{property}' of a {target.TypeName} could not be read: {LiveValue.Problem(answer, "text")}";
            return null;
        }
    }

    /// <summary>What the first batch says about the person besides identity and history.</summary>
    private sealed class ProfilePointers
    {
        public ProfilePointers(FmReference person, StageAnswers profile)
        {
            IsFemale = profile.Of(person, SelectionContract.Person.IsPersonFemale);
            DateOfBirth = profile.Of(person, SelectionContract.Person.DateOfBirth);
            Nation = LiveValue.Reference(profile.Of(person, SelectionContract.Person.Nation));
            SecondNation = LiveValue.Reference(profile.Of(person, SelectionContract.Person.SecondNationalityReference));
            CityOfBirth = LiveValue.Reference(profile.Of(person, SelectionContract.Person.CityOfBirth));
            Club = LiveValue.Reference(profile.Of(person, SelectionContract.Person.Club));

            // FM's job class is no interop reference, so the job may arrive as a record that
            // already holds its text instead of as an object to ask.
            var job = profile.Of(person, SelectionContract.Person.ContextJob);
            JobText = NonEmpty(LiveValue.Text(profile.Of(person, SelectionContract.Person.JobString)))
                ?? NonEmpty(LiveValue.MemberText(LiveValue.ValueOf(job), SelectionContract.Job.JobString));
            Job = LiveValue.Reference(job);
        }

        public ChannelAnswer IsFemale { get; }

        public ChannelAnswer DateOfBirth { get; }

        public FmReference? Nation { get; }

        public FmReference? SecondNation { get; }

        public FmReference? CityOfBirth { get; }

        public FmReference? Club { get; }

        public string? JobText { get; }

        public FmReference? Job { get; }
    }
}
