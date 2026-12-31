using System;
using System.Collections.Generic;
using System.Linq;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.ManagerCreation;

/// <summary>
/// What goes into FM's manager creation for a selected person: the two name fields, the optional
/// fields that are filled as well, and the fields that are left to the user. FM exposes a person's
/// display name and surname only, so the first name is the display name without the surname at its
/// end or its start. Text is compared as FM supplies it: no case folding and no Unicode
/// normalisation. Names that cannot be split that way are not guessed at.
/// </summary>
/// <param name="IsFemale">The pronouns to select, she/her or he/him; null leaves them to the user.</param>
/// <param name="FillsDateOfBirth">Whether the person's date of birth is filled in.</param>
/// <param name="LeftToUser">The fields the user picks themselves, in the order of FM's screens.</param>
public sealed record ManagerPersona(
    string FirstName,
    string SecondName,
    bool? IsFemale,
    bool FillsDateOfBirth,
    IReadOnlyList<PersonaField> LeftToUser)
{
    private const string NoName = "FM supplies no name for this person.";

    private const string SingleName =
        "FM supplies only a single name for this person, so the first and second name cannot be filled.";

    private const string CannotBeSplit = "FM's names for this person cannot be split into a first and a second name.";

    public string DisplayName => FirstName + " " + SecondName;

    /// <summary>The two names in the order FM uses for the people it shows surname first.</summary>
    public string SurnameFirstDisplayName => SecondName + " " + FirstName;

    /// <summary>The persona of a person of whom only the identity is known: the names, and every other field left to the user.</summary>
    public static bool TryFromIdentity(PersonIdentity identity, out ManagerPersona? persona, out string? reason) =>
        TryPlan(identity, null, out persona, out reason);

    /// <summary>
    /// Plans manager creation from a person as read from the career. The pronouns and the date of
    /// birth are filled where the person has them; the nationalities and the city of birth are
    /// always left to the user.
    /// </summary>
    public static bool TryFromPerson(PersonRecord person, out ManagerPersona? persona, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(person);
        return TryPlan(person.Identity, person.Details, out persona, out reason);
    }

    /// <summary>
    /// The labels of the fields the user fills in: those the plan leaves to them and those FM
    /// <paramref name="refused"/>, in the order of FM's screens.
    /// </summary>
    public IReadOnlyList<string> UnfilledLabels(IReadOnlyList<PersonaField> refused)
    {
        ArgumentNullException.ThrowIfNull(refused);
        return LeftToUser.Concat(refused)
            .Distinct()
            .OrderBy(field => field)
            .Select(field => field.Label())
            .ToArray();
    }

    private static bool TryPlan(PersonIdentity identity, PersonDetails? details, out ManagerPersona? persona, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(identity);
        if (!TrySplitName(identity, out var firstName, out var secondName, out reason))
        {
            persona = null;
            return false;
        }

        var fillsDateOfBirth = !string.IsNullOrWhiteSpace(details?.DateOfBirth);
        var leftToUser = new List<PersonaField>();
        if (details?.IsFemale is null)
        {
            leftToUser.Add(PersonaField.Pronouns);
        }

        if (!fillsDateOfBirth)
        {
            leftToUser.Add(PersonaField.DateOfBirth);
        }

        // What FM stores for a nationality or a city is not established, so these are never filled.
        leftToUser.Add(PersonaField.Nationality);
        if (!string.IsNullOrWhiteSpace(details?.SecondNationality))
        {
            leftToUser.Add(PersonaField.SecondNationality);
        }

        leftToUser.Add(PersonaField.CityOfBirth);
        persona = new ManagerPersona(firstName, secondName, details?.IsFemale, fillsDateOfBirth, leftToUser);
        return true;
    }

    private static bool TrySplitName(PersonIdentity identity, out string firstName, out string secondName, out string? reason)
    {
        firstName = string.Empty;
        secondName = string.Empty;
        reason = null;
        var name = (identity.Name ?? string.Empty).Trim();
        var surname = (identity.Surname ?? string.Empty).Trim();
        if (name.Length == 0 || surname.Length == 0)
        {
            reason = NoName;
            return false;
        }

        // "First Surname": the usual order.
        if (name.EndsWith(" " + surname, StringComparison.Ordinal))
        {
            firstName = name[..^surname.Length].TrimEnd();
            secondName = surname;
            return true;
        }

        // "Surname First": FM shows some people surname first.
        if (name.StartsWith(surname + " ", StringComparison.Ordinal))
        {
            firstName = name[surname.Length..].TrimStart();
            secondName = surname;
            return true;
        }

        // The surname is the whole name, or is at neither end of it. What FM holds for a person known
        // by another name is not established, and a first name FM never supplied is not invented.
        reason = string.Equals(name, surname, StringComparison.Ordinal) ? SingleName : CannotBeSplit;
        return false;
    }
}
