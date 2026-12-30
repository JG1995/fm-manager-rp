namespace FmManagerRp.Core.ManagerCreation;

/// <summary>
/// The manager-persona values FM exposes for a new human manager. Identity fields and the
/// career-background fields are populated from the selected person when available; football
/// profile fields such as reputation, coaching badge, attributes, and tendencies remain owned
/// by normal manager-creation rules.
/// </summary>
public static class ManagerPersonaFields
{
    public const string FirstName = "FirstName";
    public const string SecondName = "SecondName";
    public const string Gender = "Gender";
    public const string PastFootballCareer = "PastFootballCareer";
    public const string PastNonFootballCareerJobArea = "PastNonFootballCareerJobArea";
    public const string PastNonFootballCareerJobType = "PastNonFootballCareerJobType";
    public const string PastNonFootballCareerJobRenown = "PastNonFootballCareerJobRenown";
    public const string CoachingQualificationBadgeId = "CoachingQualificationBadgeID";
    public const string Reputation = "Reputation";
}
