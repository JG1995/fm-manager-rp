namespace FmManagerRp.Core.People;

/// <summary>
/// What FM shows about a person besides the name. Every text is display text exactly as FM supplies it;
/// null means FM supplied none.
/// </summary>
public sealed record PersonDetails(
    string? DateOfBirth = null,
    string? Nationality = null,
    string? SecondNationality = null,
    string? CityOfBirth = null,
    bool? IsFemale = null,
    string? Job = null,
    string? Club = null);
