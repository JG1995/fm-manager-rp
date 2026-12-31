using System;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Core.Creation;

namespace FmManagerRp.Adapter.Selection;

/// <summary>
/// Reads the career's human manager back from FM: who FM says the manager is, once its own UI has
/// created one. "No manager yet" is FM's empty answer, or the record FM reserves for the manager
/// when manager creation opens, which has a unique id and no names until the manager is added. An
/// answer that cannot be read is reported as unreadable, so the caller never mistakes it for a
/// manager that is absent.
/// The manager's pronouns are taken where FM says them and are unknown otherwise.
/// </summary>
internal sealed class CurrentManagerReader
{
    private readonly IGameInterop _interop;
    private readonly PersonDirectory _directory;

    public CurrentManagerReader(IGameInterop interop, PersonDirectory directory)
    {
        _interop = interop ?? throw new ArgumentNullException(nameof(interop));
        _directory = directory ?? throw new ArgumentNullException(nameof(directory));
    }

    public CurrentManagerRead Read()
    {
        var read = _interop.ReadGame();
        if (read.Game is not { } game)
        {
            // Only FM saying so makes it "no game": a read that failed leaves the answer unknown,
            // and an unknown answer must never abandon a pending operation.
            return read.IsOpen
                ? CurrentManagerRead.Unreadable(read.Error ?? "FM's running game could not be read.")
                : CurrentManagerRead.NoGame();
        }

        var managerStage = new ReadStage();
        managerStage.Add(game, SelectionContract.Game.GameCurrentManager);
        var answer = managerStage.Read(_interop).Of(game, SelectionContract.Game.GameCurrentManager);
        if (LiveValue.IsEmpty(answer))
        {
            return CurrentManagerRead.NoManager();
        }

        if (LiveValue.Reference(answer) is not { } named)
        {
            return NotAPerson(LiveValue.Problem(answer, "a person"));
        }

        if (!PersonDirectory.TryGetPerson(game, named, out var manager, out var recordHint))
        {
            return NotAPerson($"FM supplied a {named.TypeName} that is no record of the career's people.");
        }

        var identityStage = new ReadStage();
        LivePerson.AskIdentity(identityStage, manager);
        identityStage.Add(manager, SelectionContract.Person.IsPersonFemale);
        var answers = identityStage.Read(_interop);
        if (!LivePerson.TryReadUid(answers, manager, out var uid, out var problem)
            || !LivePerson.TryReadIdentity(answers, manager, uid, out var identity, out problem))
        {
            return CurrentManagerRead.Unreadable(
                $"The manager FM names in '{SelectionContract.Game.GameCurrentManager}' could not be read. {problem}");
        }

        if (string.IsNullOrWhiteSpace(identity.Name) && string.IsNullOrWhiteSpace(identity.Surname))
        {
            // FM has reserved the record and not created the manager: nobody manages this career yet.
            return CurrentManagerRead.NoManager();
        }

        _directory.Remember(uid, manager);
        return CurrentManagerRead.Read(
            identity,
            recordHint,
            LiveValue.Boolean(answers.Of(manager, SelectionContract.Person.IsPersonFemale)));
    }

    private static CurrentManagerRead NotAPerson(string why) =>
        CurrentManagerRead.Unreadable($"FM's '{SelectionContract.Game.GameCurrentManager}' could not be read: {why}");
}
