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

    public PersonaApplyResult ApplyIdentity(PersonRecord person, ManagerPersona plan)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(plan);

        var namesError = Set(() => _screen.IsNameStepOpen() ? null : NameStepClosed) ?? FillNames(plan);
        if (namesError is not null)
        {
            return PersonaApplyResult.Failed(namesError);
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
