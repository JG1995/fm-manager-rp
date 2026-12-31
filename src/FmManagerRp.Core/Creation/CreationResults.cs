using System;
using System.Collections.Generic;
using FmManagerRp.Core.ManagerCreation;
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
/// The result of carrying out a persona plan in FM's manager creation. <see cref="Refused"/> names
/// the optional fields the plan fills that FM did not take; the user fills those.
/// </summary>
/// <param name="FormUnchanged">
/// Whether manager creation still holds what it held before the attempt: nothing was written, or the
/// names were put back. False once something was written and could not be undone.
/// </param>
public sealed record PersonaApplyResult(
    bool Succeeded,
    IReadOnlyList<PersonaField> Refused,
    string? Error,
    bool FormUnchanged)
{
    public static PersonaApplyResult Applied(IReadOnlyList<PersonaField> refused) => new(true, refused, null, false);

    public static PersonaApplyResult Failed(string error, bool formUnchanged) =>
        new(false, Array.Empty<PersonaField>(), error, formUnchanged);
}

public enum GameKindStatus
{
    Supported = 0,
    NetworkGame = 1,
    FantasyDraft = 2,
    Unreadable = 3,
}

/// <summary>What kind of game is running, as far as a selection cares, or why that could not be read.</summary>
public sealed record GameKindRead(GameKindStatus Status, string? Error)
{
    public static GameKindRead Supported() => new(GameKindStatus.Supported, null);

    public static GameKindRead NetworkGame() => new(GameKindStatus.NetworkGame, null);

    public static GameKindRead FantasyDraft() => new(GameKindStatus.FantasyDraft, null);

    public static GameKindRead Unreadable(string error) => new(GameKindStatus.Unreadable, error);

    /// <summary>
    /// Why a selection is not available in this game; null when it is. A kind that could not be read
    /// is not a supported one.
    /// </summary>
    public string? Refusal => Status switch
    {
        GameKindStatus.Supported => null,
        GameKindStatus.NetworkGame => "Existing-person selection is not available in network games.",
        GameKindStatus.FantasyDraft => "Existing-person selection is not available in fantasy draft games.",
        _ => "The kind of game could not be read: " + (Error ?? "FM gave no reason."),
    };
}

public enum CurrentManagerStatus
{
    Read = 1,
    NoManager = 2,
    NoGame = 3,
    Unreadable = 4,
}

/// <summary>The career's human manager as FM reports it, or why there is none to report.</summary>
/// <param name="IsFemale">The manager's pronouns, she/her or he/him; null when FM did not say.</param>
public sealed record CurrentManagerRead(
    CurrentManagerStatus Status,
    PersonIdentity? Manager,
    int? RecordHint,
    string? Error,
    bool? IsFemale = null)
{
    public static CurrentManagerRead Read(PersonIdentity manager, int? recordHint, bool? isFemale = null) =>
        new(CurrentManagerStatus.Read, manager, recordHint, null, isFemale);

    public static CurrentManagerRead NoManager() => new(CurrentManagerStatus.NoManager, null, null, null);

    public static CurrentManagerRead NoGame() => new(CurrentManagerStatus.NoGame, null, null, null);

    public static CurrentManagerRead Unreadable(string error) =>
        new(CurrentManagerStatus.Unreadable, null, null, error);

    /// <summary>Why the manager could not be read, in words also when the read gave none.</summary>
    public string UnreadableReason => Error ?? "The career's manager could not be read.";
}
