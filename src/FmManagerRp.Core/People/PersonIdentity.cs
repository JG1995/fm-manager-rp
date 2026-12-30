namespace FmManagerRp.Core.People;

public sealed record PersonIdentity(
    int Uid,
    string FirstName,
    string SecondName,
    string CommonName,
    int? Gender = null);
