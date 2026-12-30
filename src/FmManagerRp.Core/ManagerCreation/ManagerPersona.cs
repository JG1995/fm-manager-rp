using System;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.ManagerCreation;

public sealed record ManagerPersona(string FirstName, string SecondName)
{
    public static ManagerPersona FromPerson(PersonRecord person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return FromIdentity(person.Identity);
    }

    public static ManagerPersona FromIdentity(PersonIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return new ManagerPersona(identity.FirstName, identity.SecondName);
    }
}
