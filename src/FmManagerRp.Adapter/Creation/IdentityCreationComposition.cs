using System;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.Journal;
using FmManagerRp.Core.Operations;

namespace FmManagerRp.Adapter.Creation;

public static class IdentityCreationComposition
{
    public static ExistingPersonIdentityCreation Create(
        ISelectionInterop interop,
        SelectionContract contract,
        OperationJournal journal,
        IMainThreadDispatcher dispatcher,
        OperationStateMachine? stateMachine = null,
        SelectionCompatibility? compatibility = null)
    {
        if (interop is null)
        {
            throw new ArgumentNullException(nameof(interop));
        }

        if (contract is null)
        {
            throw new ArgumentNullException(nameof(contract));
        }

        if (journal is null)
        {
            throw new ArgumentNullException(nameof(journal));
        }

        if (dispatcher is null)
        {
            throw new ArgumentNullException(nameof(dispatcher));
        }

        return new ExistingPersonIdentityCreation(
            new SelectionPersonProfilePort(new PersonProfileReader(interop, contract)),
            new SelectionManagerCreationPort(
                new ManagerCreationReader(interop, contract),
                new ManagerCreationWriter(interop, contract)),
            new MainThreadDispatchPort(dispatcher),
            journal,
            stateMachine,
            new SelectionCompatibilityGuard(
                compatibility ?? SelectionCompatibility.CurrentRuntime,
                contract));
    }
}
