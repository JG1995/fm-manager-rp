using System;
using FmManagerRp.Core.ManagerCreation;

namespace FmManagerRp.Adapter.Selection;

public sealed class ManagerCreationWriter
{
    private readonly ISelectionInterop _interop;
    private readonly SelectionContract _contract;

    public ManagerCreationWriter(ISelectionInterop interop, SelectionContract contract)
    {
        _interop = interop ?? throw new ArgumentNullException(nameof(interop));
        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
    }

    public SelectionActionResult ApplyPersona(ManagerPersona persona)
    {
        ArgumentNullException.ThrowIfNull(persona);

        if (_contract.Version != SelectionContractCatalog.CurrentVersion)
        {
            return SelectionActionResult.Failed(
                $"Unsupported selection contract version {_contract.Version}.");
        }

        var layout = _contract.Layout;
        var previousFirstName = _interop.ReadManagerPersonaMember(layout.ManagerFirstNameMember);
        if (!previousFirstName.Succeeded || previousFirstName.Value is null)
        {
            return SelectionActionResult.Failed(
                previousFirstName.Error
                ?? $"Manager persona member '{layout.ManagerFirstNameMember}' could not be read before writing.");
        }

        var firstName = _interop.WriteManagerPersonaMember(
            layout.ManagerFirstNameMember,
            InteropValue.FromString(persona.FirstName));
        if (!firstName.Succeeded)
        {
            return SelectionActionResult.Failed(
                firstName.Error ?? $"Manager persona member '{layout.ManagerFirstNameMember}' could not be written.");
        }

        var secondName = _interop.WriteManagerPersonaMember(
            layout.ManagerSecondNameMember,
            InteropValue.FromString(persona.SecondName));
        if (!secondName.Succeeded)
        {
            var error = secondName.Error
                ?? $"Manager persona member '{layout.ManagerSecondNameMember}' could not be written.";
            var rollback = _interop.WriteManagerPersonaMember(
                layout.ManagerFirstNameMember,
                previousFirstName.Value);
            if (!rollback.Succeeded)
            {
                var rollbackError = rollback.Error
                    ?? $"Manager persona member '{layout.ManagerFirstNameMember}' could not be restored.";
                error = $"{error} {rollbackError}";
            }

            return SelectionActionResult.Failed(error);
        }

        return SelectionActionResult.Ok();
    }

    public SelectionActionResult CommitCreation()
    {
        if (_contract.Version != SelectionContractCatalog.CurrentVersion)
        {
            return SelectionActionResult.Failed(
                $"Unsupported selection contract version {_contract.Version}.");
        }

        var result = _interop.CommitManagerCreation();
        return result.Succeeded
            ? SelectionActionResult.Ok()
            : SelectionActionResult.Failed(result.Error ?? "Manager creation was rejected by FM.");
    }
}
