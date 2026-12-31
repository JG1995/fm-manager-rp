using System;

namespace FmManagerRp.Core.ManagerCreation;

/// <summary>
/// The fields of FM's manager creation that a selected person has a value for besides the two
/// names, in the order of FM's screens.
/// </summary>
public enum PersonaField
{
    Pronouns = 0,
    DateOfBirth = 1,
    Nationality = 2,
    SecondNationality = 3,
    CityOfBirth = 4,
}

public static class PersonaFields
{
    /// <summary>The field's name as the user reads it.</summary>
    public static string Label(this PersonaField field) => field switch
    {
        PersonaField.Pronouns => "Pronouns",
        PersonaField.DateOfBirth => "Date of birth",
        PersonaField.Nationality => "Nationality",
        PersonaField.SecondNationality => "Second nationality",
        PersonaField.CityOfBirth => "City of birth",
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown persona field."),
    };
}
