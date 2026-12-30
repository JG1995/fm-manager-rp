namespace FM.UI
{
    public sealed class PersonReference
    {
        public int UID { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Surname { get; set; } = string.Empty;

        public string InitialSurname { get; set; } = string.Empty;

        public bool HasCommonName { get; set; }

        public bool HasNickname { get; set; }

        public int Gender { get; set; }

        public object? CareerStatsPerSeason { get; set; }

        public object? JobHistory { get; set; }

        public bool IsVirtual { get; set; }

        public bool Regenerated { get; set; }

        public bool IsHuman { get; set; }

        public bool IsRetired { get; set; }
    }

    public sealed class CareerStatsReference
    {
    }

    public sealed class JobHistoryReference
    {
    }

    public sealed class PersonSearchReference
    {
        public object? PersonList { get; set; }

        public int PersonListCount { get; set; }

        public object? PersonFilter { get; set; }

        public bool PersonSearchIsShortlist { get; set; }
    }

    public sealed class ManagerPersonaReference
    {
        public int UID { get; set; }

        public string FirstName { get; set; } = string.Empty;

        public string SecondName { get; set; } = string.Empty;

        public int Gender { get; set; }

        public int PastFootballCareer { get; set; }

        public int PastNonFootballCareerJobArea { get; set; }

        public int PastNonFootballCareerJobType { get; set; }

        public int PastNonFootballCareerJobRenown { get; set; }

        public int CoachingQualificationBadgeID { get; set; }

        public int Reputation { get; set; }
    }

    public sealed class ManagerPersonaModule
    {
    }

    public sealed class GameReference
    {
    }

    public static class DatabaseTableType
    {
        public const int Person = 1;

        public const int PlayingHistory = 2;

        public const int NonPlayingHistory = 3;
    }
}

namespace FM.GamePlugin
{
    public static class ActionID
    {
        public const int HumanEditManager = 1;
    }

    public static class InteropEventIDs
    {
        public const int EventFmxAddManager = 65;

        public const int EventFmxNewGameCreated = 6;
    }

    public static class UiRecordID
    {
        public const int PersonSearch = 73;

        public const int PersonFilter = 72;

        public const int DatabaseRecord = 28;
    }
}
