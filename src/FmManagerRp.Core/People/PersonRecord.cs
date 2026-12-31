namespace FmManagerRp.Core.People;

/// <summary>
/// A person as read from the career. A null <see cref="History"/> means the history could not be read,
/// which is not the same as an empty one. <see cref="RecordHint"/> is where FM keeps the record in the
/// current career: it helps to find the person again and never identifies them.
/// </summary>
public sealed record PersonRecord(
    PersonIdentity Identity,
    PersonHistory? History = null,
    PersonTraits? Traits = null,
    PersonDetails? Details = null,
    int? RecordHint = null);
