using System;
using System.Collections.Generic;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.ManagerCreation;

namespace FmManagerRp.Adapter.Selection;

/// <summary>
/// Writes only the manager-persona fields owned by existing-person selection: the captured name
/// fields and, when present on the mapped persona, the real FM career-background fields. Writes
/// are rolled back when a later field fails so ordinary manager creation is not left half edited.
/// </summary>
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
        var writes = new List<(string Member, InteropValue Previous, InteropValue Next)>();
        var previousFirstName = _interop.ReadManagerPersonaMember(layout.ManagerFirstNameMember);
        if (!previousFirstName.Succeeded || previousFirstName.Value is null)
        {
            return SelectionActionResult.Failed(
                previousFirstName.Error
                ?? $"Manager persona member '{layout.ManagerFirstNameMember}' could not be read before writing.");
        }

        var previousSecondName = _interop.ReadManagerPersonaMember(layout.ManagerSecondNameMember);
        if (!previousSecondName.Succeeded || previousSecondName.Value is null)
        {
            return SelectionActionResult.Failed(
                previousSecondName.Error
                ?? $"Manager persona member '{layout.ManagerSecondNameMember}' could not be read before writing.");
        }

        writes.Add((layout.ManagerFirstNameMember, previousFirstName.Value, InteropValue.FromString(persona.FirstName)));
        writes.Add((layout.ManagerSecondNameMember, previousSecondName.Value, InteropValue.FromString(persona.SecondName)));
        AddOptionalInt(writes, layout.ManagerGenderMember, persona.Gender);
        AddOptionalInt(writes, layout.ManagerPastFootballCareerMember, persona.PastFootballCareer);
        AddOptionalInt(writes, layout.ManagerPastNonFootballCareerJobAreaMember, persona.PastNonFootballCareerJobArea);
        AddOptionalInt(writes, layout.ManagerPastNonFootballCareerJobTypeMember, persona.PastNonFootballCareerJobType);
        AddOptionalInt(writes, layout.ManagerPastNonFootballCareerJobRenownMember, persona.PastNonFootballCareerJobRenown);

        // Read all previous values before the first write so a failed write can restore every field.
        var prepared = new List<(string Member, InteropValue Previous, InteropValue Next)>(writes.Count);
        foreach (var write in writes)
        {
            if (write.Member == layout.ManagerFirstNameMember || write.Member == layout.ManagerSecondNameMember)
            {
                prepared.Add(write);
                continue;
            }

            var previous = _interop.ReadManagerPersonaMember(write.Member);
            if (!previous.Succeeded || previous.Value is null)
            {
                return SelectionActionResult.Failed(
                    previous.Error ?? $"Manager persona member '{write.Member}' could not be read before writing.");
            }

            prepared.Add((write.Member, previous.Value, write.Next));
        }

        var applied = new List<(string Member, InteropValue Previous)>(prepared.Count);
        foreach (var write in prepared)
        {
            var result = _interop.WriteManagerPersonaMember(write.Member, write.Next);
            if (result.Succeeded)
            {
                applied.Add((write.Member, write.Previous));
                continue;
            }

            var error = result.Error ?? $"Manager persona member '{write.Member}' could not be written.";
            for (var index = applied.Count - 1; index >= 0; index--)
            {
                var rollback = _interop.WriteManagerPersonaMember(applied[index].Member, applied[index].Previous);
                if (!rollback.Succeeded)
                {
                    var rollbackError = rollback.Error ?? $"Manager persona member '{applied[index].Member}' could not be restored.";
                    error = $"{error} {rollbackError}";
                }
            }

            return SelectionActionResult.Failed(error);
        }

        return SelectionActionResult.Ok();
    }

    public ManagerCommitResult CommitCreation()
    {
        if (_contract.Version != SelectionContractCatalog.CurrentVersion)
        {
            return ManagerCommitResult.Rejected(
                $"Unsupported selection contract version {_contract.Version}.");
        }

        var result = _interop.CommitManagerCreation();
        return result.Status switch
        {
            InteropCommitStatus.Committed => ManagerCommitResult.Committed(),
            InteropCommitStatus.Unconfirmed => ManagerCommitResult.Unconfirmed(
                result.Error ?? "FM did not confirm manager creation after the creation event."),
            _ => ManagerCommitResult.Rejected(result.Error ?? "Manager creation was rejected by FM."),
        };
    }

    private static void AddOptionalInt(
        List<(string Member, InteropValue Previous, InteropValue Next)> writes,
        string member,
        int? value)
    {
        if (value.HasValue)
        {
            writes.Add((member, InteropValue.Null, InteropValue.FromInteger(value.Value)));
        }
    }
}
