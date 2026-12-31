using System;
using System.Collections.Generic;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.People;

namespace FmManagerRp.Adapter.Selection;

/// <summary>
/// Carries out the core's persona plan in FM's manager creation through FM's own controls, which
/// stay FM's: every field remains editable and FM's validation is untouched. The two names are
/// written together or not at all; the pronouns and the date of birth the plan fills are written
/// where FM takes them, and one FM does not take is reported back. Called on the worker; each
/// call to the screen is made on the game's main thread.
/// </summary>
internal sealed class LiveManagerCreationPort : IManagerCreationPort
{
    private const string NameStepClosed =
        "Open the name step of manager creation before applying an existing person.";

    private const string NetworkGame = "Existing-person selection is not available in network games.";
    private const string FantasyDraft = "Existing-person selection is not available in fantasy draft games.";
    private const string UnknownKindOfGame = "The kind of game could not be read: ";

    private readonly IGameInterop _interop;
    private readonly IManagerCreationScreen _screen;
    private readonly PersonaSourceCache _personaSources;
    private readonly IMainThreadDispatcher _dispatcher;
    private readonly Func<CurrentManagerRead> _readCurrentManager;

    /// <param name="readCurrentManager">Reads the career's human manager; it marshals its own FM calls.</param>
    public LiveManagerCreationPort(
        IGameInterop interop,
        IManagerCreationScreen screen,
        PersonaSourceCache personaSources,
        IMainThreadDispatcher dispatcher,
        Func<CurrentManagerRead> readCurrentManager)
    {
        _interop = interop ?? throw new ArgumentNullException(nameof(interop));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _personaSources = personaSources ?? throw new ArgumentNullException(nameof(personaSources));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _readCurrentManager = readCurrentManager ?? throw new ArgumentNullException(nameof(readCurrentManager));
    }

    public PersonaApplyResult ApplyIdentity(PersonRecord person, ManagerPersona plan)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(plan);

        var stepClosed = Set(() => _screen.IsNameStepOpen() ? null : NameStepClosed);
        if (stepClosed is not null)
        {
            // Nothing was written yet.
            return PersonaApplyResult.Failed(stepClosed, formUnchanged: true);
        }

        if (FillNames(plan) is { } namesNotFilled)
        {
            return namesNotFilled;
        }

        var refused = new List<PersonaField>();
        if (plan.IsFemale is { } female && Set(() => _screen.SetGender(female)) is not null)
        {
            refused.Add(PersonaField.Pronouns);
        }

        // The plan says that the date is filled; FM's own value for it is what the person's read kept.
        if (plan.FillsDateOfBirth
            && (GameDateOf(_personaSources.TryGet(person.Identity.Uid)) is not { } dateOfBirth
                || Set(() => _screen.SetDateOfBirth(dateOfBirth)) is not null))
        {
            refused.Add(PersonaField.DateOfBirth);
        }

        return PersonaApplyResult.Applied(refused);
    }

    public CurrentManagerRead ReadCurrentManager() => _readCurrentManager();

    public string? UnsupportedGameReason()
    {
        var read = _interop.ReadGame();
        if (read.Game is not { } game)
        {
            // That no game is open is the manager read's to report. A game that could not be read
            // is of an unknown kind, and an unknown kind is not a supported one.
            return read.IsOpen ? UnknownKindOfGame + (read.Error ?? "FM's running game could not be read.") : null;
        }

        var stage = new ReadStage();
        stage.Add(game, SelectionContract.Game.IsOnlineGame);
        stage.Add(game, SelectionContract.Game.IsFantasyDraftGame);
        var answers = stage.Read(_interop);
        return RefusalFor(answers.Of(game, SelectionContract.Game.IsOnlineGame), NetworkGame)
            ?? RefusalFor(answers.Of(game, SelectionContract.Game.IsFantasyDraftGame), FantasyDraft);
    }

    /// <summary>The refusal when FM says yes, none when it says no or leaves the flag empty, and otherwise that the flag could not be read.</summary>
    private static string? RefusalFor(ChannelAnswer flag, string refusal)
    {
        if (LiveValue.Boolean(flag) is { } yes)
        {
            return yes ? refusal : null;
        }

        return LiveValue.IsEmpty(flag) ? null : UnknownKindOfGame + LiveValue.Problem(flag, "a yes/no value");
    }

    /// <summary>
    /// Writes both names and reads them back; on any doubt both fields get back what they held. Null
    /// when FM took them; otherwise the failure, which says whether the fields hold what they held.
    /// </summary>
    private PersonaApplyResult? FillNames(ManagerPersona names)
    {
        var before = ReadNames();
        if (!before.Succeeded)
        {
            return PersonaApplyResult.Failed(
                "The name fields of manager creation could not be read, so nothing was filled in: " + before.Error,
                formUnchanged: true);
        }

        var error = WriteNames(names.FirstName, names.SecondName);
        if (error is null)
        {
            return null;
        }

        var restoreError = WriteNames(before.FirstName, before.SecondName);
        return PersonaApplyResult.Failed(
            "FM did not take the selected names: " + error + (restoreError is null
                ? " The name fields hold what they held before."
                : " The name fields could not be put back either (" + restoreError + "); check both before continuing."),
            formUnchanged: restoreError is null);
    }

    private string? WriteNames(string firstName, string secondName)
    {
        var error = Set(() => _screen.SetNames(firstName, secondName));
        if (error is not null)
        {
            return error;
        }

        var shown = ReadNames();
        if (!shown.Succeeded)
        {
            return shown.Error;
        }

        // FM's boxes filter and shorten what they are given; a name they changed was not taken.
        return string.Equals(shown.FirstName, firstName, StringComparison.Ordinal)
            && string.Equals(shown.SecondName, secondName, StringComparison.Ordinal)
                ? null
                : $"The name fields hold “{shown.FirstName}” and “{shown.SecondName}” instead of “{firstName}” and “{secondName}”.";
    }

    /// <summary>FM's own date value of the person, when it is of the type FM's date control takes.</summary>
    private static object? GameDateOf(PersonaSource? source) =>
        source?.DateOfBirth is InteropOpaqueValue { TypeName: SelectionContract.ManagerCreation.GameDateType }
            ? source.DateOfBirthNative
            : null;

    private ManagerNamesRead ReadNames() => OnMainThread(_screen.ReadNames, ManagerNamesRead.Failed);

    /// <summary>Makes one change on the screen; null when FM took it, otherwise why not.</summary>
    private string? Set(Func<string?> change) => OnMainThread(change, error => error);

    private T OnMainThread<T>(Func<T> call, Func<string, T> unreachable)
    {
        try
        {
            return _dispatcher.Invoke(call);
        }
        catch (Exception exception)
        {
            return unreachable("FM's manager creation could not be reached: " + GameFailure.Reason(exception));
        }
    }
}
