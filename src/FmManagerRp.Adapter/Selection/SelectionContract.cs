using System.Collections.Generic;
using System.Linq;
using FmManagerRp.Adapter.Interop;

namespace FmManagerRp.Adapter.Selection;

/// <summary>A property the selection needs on one of FM's reference classes.</summary>
internal sealed record RequiredMember(string TypeName, string Member)
{
    public override string ToString() => TypeName + "." + Member;
}

/// <summary>
/// Every FM name the existing-person selection depends on, in one place: the reference classes,
/// their properties, the members of history rows, the pairs that address a database record, the
/// events it watches for and the one it sends, and the elements and values of manager creation.
/// How each fact was established is in .wiki/GAME-INTERNALS.md. The compatibility guard looks the
/// classes and properties up in the running game before any is used.
/// </summary>
internal static class SelectionContract
{
    /// <summary>The product version of <c>game_plugin.dll</c> these names were established on.</summary>
    public const string SupportedGameBuild = "27.2.1+2536568";

    public static IReadOnlyCollection<string> SupportedGameBuilds { get; } = new[] { SupportedGameBuild };

    /// <summary>The reference classes and properties the running game must have.</summary>
    public static IReadOnlyList<RequiredMember> RequiredMembers { get; } = new[]
    {
        Members(Game.Type, Game.Search, Game.GameCurrentManager, Game.IsOnlineGame, Game.IsFantasyDraftGame),
        Members(Search.Type, Search.Name, Search.PersonList, Search.SearchIsFinished),
        Members(
            SearchResult.Type,
            SearchResult.RowData,
            SearchResult.LinkedRecord,
            SearchResult.Name,
            SearchResult.JobString,
            SearchResult.Nation),
        Members(
            Person.Type,
            Person.UniqueId,
            Person.Name,
            Person.Surname,
            Person.IsVirtual,
            Person.Regenerated,
            Person.IsHuman,
            Person.IsRetired,
            Person.IsPersonFemale,
            Person.DateOfBirth,
            Person.Nation,
            Person.SecondNationalityReference,
            Person.CityOfBirth,
            Person.Club,
            Person.JobString,
            Person.ContextJob,
            Person.CareerStatsPerSeason,
            Person.StaffHistory),
        Members(Job.Type, Job.JobString),
        Members(Named.Nation, Named.Name),
        Members(Named.City, Named.Name),
        Members(Named.Club, Named.Name),
        Members(Named.Team, Named.Name),
        Members(Named.Competition, Named.Name),
    }.SelectMany(members => members).ToArray();

    public static IReadOnlyList<string> RequiredTypes { get; } =
        RequiredMembers.Select(member => member.TypeName).Distinct().ToArray();

    private static IEnumerable<RequiredMember> Members(string typeName, params string[] members) =>
        members.Select(member => new RequiredMember(typeName, member));

    /// <summary>The running game.</summary>
    public static class Game
    {
        public const string Type = "FM.UI.GameReference";
        public const string Search = "Search";
        public const string GameCurrentManager = "GameCurrentManager";

        /// <summary>True for a network game.</summary>
        public const string IsOnlineGame = "IsOnlineGame";

        /// <summary>True for a fantasy draft.</summary>
        public const string IsFantasyDraftGame = "IsFantasyDraftGame";
    }

    /// <summary>FM's global search, which hangs off the game.</summary>
    public static class Search
    {
        public const string Type = "FM.UI.SearchReference";

        /// <summary>The search text. FM's own text box writes it through its channel.</summary>
        public const string Name = "Name";

        /// <summary>The people found: a list of search results.</summary>
        public const string PersonList = "PersonList";

        public const string SearchIsFinished = "SearchIsFinished";

        /// <summary><c>EventFmxSearchReset</c>, sent to the search itself, clears it.</summary>
        public const uint ResetEvent = 1634760547;
    }

    /// <summary>One row of a result list.</summary>
    public static class SearchResult
    {
        public const string Type = "FM.UI.SearchResultReference";

        /// <summary>The person the row stands for.</summary>
        public const string RowData = "RowData";

        /// <summary>Where the person is looked for when <see cref="RowData"/> is not a person.</summary>
        public const string LinkedRecord = "LinkedRecord";

        public const string Name = "Name";
        public const string JobString = "JobString";
        public const string Nation = "Nation";
    }

    public static class Person
    {
        public const string Type = "FM.UI.PersonReference";
        public const string UniqueId = "UniqueId";

        /// <summary>The display name. FM has no first-name or common-name property.</summary>
        public const string Name = "Name";

        public const string Surname = "Surname";

        /// <summary>True for a person FM generated.</summary>
        public const string IsVirtual = "IsVirtual";

        /// <summary>True for a newgen.</summary>
        public const string Regenerated = "Regenerated";

        public const string IsHuman = "IsHuman";
        public const string IsRetired = "IsRetired";
        public const string IsPersonFemale = "IsPersonFemale";
        public const string DateOfBirth = "DateOfBirth";
        public const string Nation = "Nation";
        public const string SecondNationalityReference = "SecondNationalityReference";
        public const string CityOfBirth = "CityOfBirth";
        public const string Club = "Club";
        public const string JobString = "JobString";
        public const string ContextJob = "ContextJob";

        /// <summary>The playing history: one row a season.</summary>
        public const string CareerStatsPerSeason = "CareerStatsPerSeason";

        /// <summary>The non-playing history: one row a job.</summary>
        public const string StaffHistory = "StaffHistory";

        /// <summary>
        /// Properties no read uses, asked only while the interop trace is on so that their answers
        /// reach it: the nation of birth, and the history lists besides the two the preview reads.
        /// Which of them each kind of person answers can only be seen in a running game. They are
        /// not required members, and compatibility does not depend on them.
        /// </summary>
        public static IReadOnlyList<string> TraceProbes { get; } = new[]
        {
            "NationOfBirth",
            "HistorySummaryByTeam",
            "JobHistory",
            "ManagerHistory",
            "CareerStatsPerSeasonLeagueOnly",
        };
    }

    public static class Job
    {
        public const string Type = "FM.UI.JobReference";
        public const string JobString = "JobString";
    }

    /// <summary>The objects a read takes only the name of.</summary>
    public static class Named
    {
        public const string Name = "Name";
        public const string Nation = "FM.UI.NationReference";
        public const string City = "FM.UI.CityReference";
        public const string Club = "FM.UI.ClubReference";
        public const string Team = "FM.UI.TeamReference";
        public const string Competition = "FM.UI.CompReference";
    }

    /// <summary>The members of a playing-history row.</summary>
    public static class PlayingRow
    {
        public const string SeasonYearLong = "SeasonYearLong";

        /// <summary>The season when <see cref="SeasonYearLong"/> holds none.</summary>
        public const string SeasonYear = "SeasonYear";

        public const string Team = "Team";

        /// <summary>The row's own text for the club when <see cref="Team"/> is no reference.</summary>
        public const string Name = "Name";

        public const string Division = "Division";
        public const string Appearances = "Appearances";
        public const string Goals = "Goals";
    }

    /// <summary>The members of a non-playing-history row.</summary>
    public static class NonPlayingRow
    {
        public const string DateYearsRange = "DateYearsRange";
        public const string Team = "Team";
        public const string ContextJob = "ContextJob";
    }

    /// <summary>The pairs that address a record of the career's database.</summary>
    public static class Record
    {
        public const int DatabaseRecordKind = 28;

        /// <summary><c>DatabaseTableType.Person</c>.</summary>
        public const int PersonTable = 1;

        /// <summary>The index shares its pair with the table, which takes the top byte.</summary>
        public const int MaxIndex = 0x00FF_FFFF;

        /// <summary>How far the table is shifted above the index in that pair.</summary>
        public const int TableShift = 24;

        /// <summary>The kind of reference (<c>UiRecordID</c>).</summary>
        public static uint KindKey { get; } = FourCharacterCode.Of("110 ");

        /// <summary>The session, which FM's native core attaches to every reference it hands out.</summary>
        public static uint SessionKey { get; } = FourCharacterCode.Of("Guid");

        /// <summary>The table in the top byte and the record's index in the career below it.</summary>
        public static uint DatabaseRecordKey { get; } = FourCharacterCode.Of("dref");
    }

    /// <summary>The events of FM's own UI the plugin takes note of (<c>FM.GamePlugin.InteropEventIDs</c>).</summary>
    public static class Events
    {
        /// <summary><c>EventFmxCreateGame</c>.</summary>
        public const uint CreateGame = 5;

        /// <summary><c>EventFmxLoadGame</c>.</summary>
        public const uint LoadGame = 8;

        /// <summary><c>EventFmxLoadedSaveGame</c>.</summary>
        public const uint LoadedSaveGame = 10;

        /// <summary><c>EventFmxContinueGame</c>.</summary>
        public const uint ContinueGame = 13;

        /// <summary><c>EventFmxAddManager</c>: FM adds the manager its creation screens described.</summary>
        public const uint AddManager = 65;

        /// <summary><c>EventFmxAbortAddManager</c>.</summary>
        public const uint AbortAddManager = 67;
    }

    /// <summary>FM's manager creation: the names FM gives its UI elements, and the values its controls take.</summary>
    public static class ManagerCreation
    {
        /// <summary>The first-name field. Only the Name step has it, so it also tells that the step is on screen.</summary>
        public const string FirstNameTemplate = "first-name-template";

        public const string LastNameTemplate = "last-name-template";

        /// <summary>The text box inside a name field.</summary>
        public const string NameBox = "Box";

        /// <summary>The area that holds the pronoun options.</summary>
        public const string Pronouns = "pronouns";

        public const string Calendar = "CalendarWidget";

        /// <summary>The date-of-birth control inside the calendar.</summary>
        public const string DateSelector = "DateSelectorWidget";

        /// <summary>The element whose children are the step's blocks.</summary>
        public const string StepContent = "Content";

        /// <summary>The step's heading, the first of those blocks.</summary>
        public const string StepHeader = "Header";

        /// <summary>The layer of a UI document that FM's modal dialogs are children of.</summary>
        public const string ModalLayer = "ModalDialog";

        /// <summary>The position of He/Him among FM's pronoun options; <c>manager.Gender</c> holds the same number.</summary>
        public const int HeHimIndex = 0;

        /// <summary>The position of She/Her.</summary>
        public const int SheHerIndex = 1;

        /// <summary>The type of FM's own date value, the only one its date control takes.</summary>
        public const string GameDateType = "FM.GamePlugin.GameDate";
    }
}
