using System;
using System.Collections.Generic;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.People;

namespace FmManagerRp.Tests.TestSupport;

/// <summary>FM's manager creation, held in memory: it records what was filled in and answers who the manager is.</summary>
internal sealed class FakeManagerCreationPort : IManagerCreationPort
{
    public PersonaApplyResult ApplyResult { get; set; } = PersonaApplyResult.Applied(Array.Empty<PersonaField>());

    public CurrentManagerRead CurrentManager { get; set; } = CurrentManagerRead.NoManager();

    /// <summary>Why the running game is not one the selection supports; null for a single-player career.</summary>
    public string? UnsupportedGame { get; set; }

    /// <summary>Runs when the identity is about to be filled in, so a test can check what was done before.</summary>
    public Action? BeforeApply { get; set; }

    public List<(PersonRecord Person, ManagerPersona Plan)> Applied { get; } = new();

    public int CurrentManagerReads { get; private set; }

    public int UnsupportedGameChecks { get; private set; }

    public PersonaApplyResult ApplyIdentity(PersonRecord person, ManagerPersona plan)
    {
        BeforeApply?.Invoke();
        Applied.Add((person, plan));
        return ApplyResult;
    }

    public CurrentManagerRead ReadCurrentManager()
    {
        CurrentManagerReads++;
        return CurrentManager;
    }

    public string? UnsupportedGameReason()
    {
        UnsupportedGameChecks++;
        return UnsupportedGame;
    }

    /// <summary>
    /// Lets FM create the manager from the names and pronouns that were filled in last, as its own
    /// start-game button does.
    /// </summary>
    public void CreateManagerFromAppliedNames(int managerUid, int? recordHint = null)
    {
        var plan = Applied[^1].Plan;
        CurrentManager = CurrentManagerRead.Read(
            new PersonIdentity(managerUid, plan.DisplayName, plan.SecondName),
            recordHint,
            plan.IsFemale);
    }
}
