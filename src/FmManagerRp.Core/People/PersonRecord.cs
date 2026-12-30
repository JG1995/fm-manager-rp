namespace FmManagerRp.Core.People;

public sealed record PersonRecord(PersonIdentity Identity, PersonHistory? History = null, PersonTraits? Traits = null);
