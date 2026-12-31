namespace FmManagerRp.Core.People;

/// <summary>
/// Who a person is, as FM exposes it: the unique id, the display name and the surname.
/// FM has no first-name or common-name property, so none is modelled here.
/// </summary>
public sealed record PersonIdentity(int Uid, string Name, string Surname);
