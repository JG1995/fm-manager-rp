using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Selection;

/// <summary>
/// A person as a search supplies them, before the slower read of their history. A null
/// <see cref="Traits"/> means the eligibility data could not be read.
/// </summary>
public sealed record PersonSummary(
    PersonIdentity Identity,
    PersonTraits? Traits,
    PersonDetails? Details,
    int? RecordHint = null);
