using System;
using System.Collections.Generic;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Creation;

/// <summary>
/// The answer to a live read. A read that fails says nothing about the career; a read that succeeds
/// without a value says the career holds no such record.
/// </summary>
public sealed record CreationReadResult<T>(bool Succeeded, T? Value, string? Error);

public static class CreationReadResult
{
    public static CreationReadResult<T> Success<T>(T value) => new(true, value, null);

    /// <summary>The read worked and the career holds no such record.</summary>
    public static CreationReadResult<T> NotFound<T>(string? error = null) => new(true, default, error);

    public static CreationReadResult<T> Failure<T>(string error) => new(false, default, error);
}

/// <summary>
/// The result of filling the selected identity into FM's manager creation.
/// <see cref="UnfilledFields"/> names the optional fields FM did not accept; the user fills those.
/// </summary>
public sealed record PersonaApplyResult(bool Succeeded, IReadOnlyList<string> UnfilledFields, string? Error)
{
    public static PersonaApplyResult Applied(IReadOnlyList<string> unfilledFields) => new(true, unfilledFields, null);

    public static PersonaApplyResult Failed(string error) => new(false, Array.Empty<string>(), error);
}

public enum CurrentManagerStatus
{
    Read = 1,
    NoManager = 2,
    NoGame = 3,
    Unreadable = 4,
}

/// <summary>The career's human manager as FM reports it, or why there is none to report.</summary>
public sealed record CurrentManagerRead(
    CurrentManagerStatus Status,
    PersonIdentity? Manager,
    int? RecordHint,
    string? Error)
{
    public static CurrentManagerRead Read(PersonIdentity manager, int? recordHint) =>
        new(CurrentManagerStatus.Read, manager, recordHint, null);

    public static CurrentManagerRead NoManager() => new(CurrentManagerStatus.NoManager, null, null, null);

    public static CurrentManagerRead NoGame() => new(CurrentManagerStatus.NoGame, null, null, null);

    public static CurrentManagerRead Unreadable(string error) =>
        new(CurrentManagerStatus.Unreadable, null, null, error);
}
