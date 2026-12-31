using System;
using System.Collections.Generic;
using FmManagerRp.Adapter.Fm;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.People;

namespace FmManagerRp.Adapter.Selection;

/// <summary>
/// Fills a selected person's identity into FM's manager creation through FM's own controls, which
/// stay FM's: every field remains editable and FM's validation is untouched. The two names are
/// written together or not at all; pronouns and date of birth are filled where FM takes them, and
/// what is not filled is named so the user picks it. Called on the worker; each call to the
/// screen is made on the game's main thread.
/// </summary>
internal sealed class LiveManagerCreationPort : IManagerCreationPort
{
    private const string GameDateType = "FM.GamePlugin.GameDate";

    private const string NameStepClosed =
        "Open the name step of manager creation before applying an existing person.";

    private readonly IManagerCreationScreen _screen;
    private readonly PersonaSourceCache _personaSources;
    private readonly IMainThreadDispatcher _dispatcher;
    private readonly Func<CurrentManagerRead> _readCurrentManager;

    /// <param name="readCurrentManager">Reads the career's human manager; it marshals its own FM calls.</param>
    public LiveManagerCreationPort(
        IManagerCreationScreen screen,
        PersonaSourceCache personaSources,
        IMainThreadDispatcher dispatcher,
        Func<CurrentManagerRead> readCurrentManager)
    {
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _personaSources = personaSources ?? throw new ArgumentNullException(nameof(personaSources));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _readCurrentManager = readCurrentManager ?? throw new ArgumentNullException(nameof(readCurrentManager));
    }

    public PersonaApplyResult ApplyIdentity(PersonRecord person, ManagerPersona names)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(names);

        var namesError = Set(() => _screen.IsNameStepOpen() ? null : NameStepClosed) ?? FillNames(names);
        if (namesError is not null)
        {
            return PersonaApplyResult.Failed(namesError);
        }

        // Named as FM labels them, in the order of FM's screens.
        var unfilled = new List<string>();
        var source = _personaSources.TryGet(person.Identity.Uid);
        if (source?.IsFemale is not { } female || Set(() => _screen.SetGender(female)) is not null)
        {
            unfilled.Add("Pronouns");
        }

        if (GameDateOf(source) is not { } dateOfBirth || Set(() => _screen.SetDateOfBirth(dateOfBirth)) is not null)
        {
            unfilled.Add("Date of birth");
        }

        // What FM's nationality and city dropdowns store is not established, so they are never written.
        unfilled.Add("Nationality");
        if (!string.IsNullOrWhiteSpace(person.Details?.SecondNationality))
        {
            unfilled.Add("Second nationality");
        }

        unfilled.Add("City of birth");
        return PersonaApplyResult.Applied(unfilled);
    }

    public CurrentManagerRead ReadCurrentManager() => _readCurrentManager();

    /// <summary>Writes both names and reads them back; on any doubt both fields get back what they held. Null when FM took them.</summary>
    private string? FillNames(ManagerPersona names)
    {
        var before = ReadNames();
        if (!before.Succeeded)
        {
            return "The name fields of manager creation could not be read, so nothing was filled in: " + before.Error;
        }

        var error = WriteNames(names.FirstName, names.SecondName);
        if (error is null)
        {
            return null;
        }

        var restoreError = WriteNames(before.FirstName, before.SecondName);
        return "FM did not take the selected names: " + error + (restoreError is null
            ? " The name fields hold what they held before."
            : " The name fields could not be put back either (" + restoreError + "); check both before continuing.");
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
        source?.DateOfBirth is InteropOpaqueValue { TypeName: GameDateType } ? source.DateOfBirthNative : null;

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
