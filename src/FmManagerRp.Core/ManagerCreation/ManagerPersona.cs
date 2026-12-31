using System;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.ManagerCreation;

/// <summary>
/// The two name fields of FM's manager creation. FM exposes a person's display name and surname only,
/// so the names are derived from those two and compared as FM supplies them: no case folding and no
/// Unicode normalisation.
/// </summary>
public sealed record ManagerPersona(string FirstName, string SecondName)
{
    private const string NoName = "FM supplies no name for this person.";

    private const string SingleName =
        "FM supplies only a single name for this person, so the first and second name cannot be filled.";

    public string DisplayName => FirstName + " " + SecondName;

    public static bool TryFromIdentity(PersonIdentity identity, out ManagerPersona? persona, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(identity);

        persona = null;
        reason = null;
        var name = (identity.Name ?? string.Empty).Trim();
        var surname = (identity.Surname ?? string.Empty).Trim();
        if (name.Length == 0 || surname.Length == 0)
        {
            reason = NoName;
            return false;
        }

        if (name.EndsWith(" " + surname, StringComparison.Ordinal))
        {
            var beforeSurname = name[..^surname.Length].TrimEnd();
            if (beforeSurname.Length > 0)
            {
                persona = new ManagerPersona(beforeSurname, surname);
                return true;
            }
        }

        if (!string.Equals(name, surname, StringComparison.Ordinal))
        {
            // A person known by another name than the surname.
            persona = new ManagerPersona(name, surname);
            return true;
        }

        var lastSpace = name.LastIndexOf(' ');
        if (lastSpace < 0)
        {
            reason = SingleName;
            return false;
        }

        // The surname holds the whole name.
        persona = new ManagerPersona(name[..lastSpace].TrimEnd(), name[(lastSpace + 1)..]);
        return true;
    }
}
