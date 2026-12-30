using System;
using FmManagerRp.Core.Creation;

namespace FmManagerRp.Adapter.Selection;

public sealed record ManagerPersonaSnapshot(int PersonaUid, string FirstName, string SecondName);

public sealed class ManagerCreationReader
{
    private readonly ISelectionInterop _interop;
    private readonly SelectionContract _contract;

    public ManagerCreationReader(ISelectionInterop interop, SelectionContract contract)
    {
        _interop = interop ?? throw new ArgumentNullException(nameof(interop));
        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
    }

    public SelectionReadResult<ManagerPersonaSnapshot> ReadPersona()
    {
        if (_contract.Version != SelectionContractCatalog.CurrentVersion)
        {
            return SelectionResults.Failure<ManagerPersonaSnapshot>(
                $"Unsupported selection contract version {_contract.Version}.");
        }

        var layout = _contract.Layout;
        var uidRead = _interop.ReadManagerPersonaMember(layout.ManagerPersonaUidMember);
        if (!uidRead.Succeeded || uidRead.Value is not InteropIntegerValue uidValue || uidValue.Value <= 0 || uidValue.Value > int.MaxValue)
        {
            return SelectionResults.Failure<ManagerPersonaSnapshot>(
                uidRead.Error ?? $"Manager persona member '{layout.ManagerPersonaUidMember}' is unavailable or invalid.");
        }

        if (!TryReadText(layout.ManagerFirstNameMember, out var firstName, out var error)
            || !TryReadText(layout.ManagerSecondNameMember, out var secondName, out error))
        {
            return SelectionResults.Failure<ManagerPersonaSnapshot>(error!);
        }

        return SelectionResults.Success(
            new ManagerPersonaSnapshot((int)uidValue.Value, firstName!, secondName!));
    }

    public CreatedManagerUidReadResult ReadCreatedManagerUid()
    {
        if (_contract.Version != SelectionContractCatalog.CurrentVersion)
        {
            return CreatedManagerUidReadResult.Unreadable(
                $"Unsupported selection contract version {_contract.Version}.");
        }

        var read = _interop.ReadCreatedManagerUid();
        if (!read.Succeeded)
        {
            return CreatedManagerUidReadResult.Unreadable(
                read.Error ?? "The created manager UID is unreadable.");
        }

        if (read.Value is InteropNullValue)
        {
            return CreatedManagerUidReadResult.Missing();
        }

        if (read.Value is not InteropIntegerValue uidValue)
        {
            return CreatedManagerUidReadResult.Invalid("The created manager UID is unavailable or invalid.");
        }

        if (uidValue.Value <= 0 || uidValue.Value > int.MaxValue)
        {
            return CreatedManagerUidReadResult.Invalid("The created manager UID must be a positive identifier.");
        }

        return CreatedManagerUidReadResult.Read((int)uidValue.Value);
    }

    public SelectionReadResult<int?> ReadCreatedManagerUidIfPresent()
    {
        var read = ReadCreatedManagerUid();
        return read.Status switch
        {
            CreatedManagerUidReadStatus.Read => SelectionResults.Success<int?>(read.Uid!.Value),
            CreatedManagerUidReadStatus.Missing => SelectionResults.Success<int?>(null),
            _ => SelectionResults.Failure<int?>(read.Error ?? "The created manager UID is unreadable."),
        };
    }

    public SelectionReadResult<int> ReadNewManagerUid(int originalUid)
    {
        if (_contract.Version != SelectionContractCatalog.CurrentVersion)
        {
            return SelectionResults.Failure<int>(
                $"Unsupported selection contract version {_contract.Version}.");
        }

        if (originalUid <= 0)
        {
            return SelectionResults.Failure<int>("The original person UID must be positive.");
        }

        var createdRead = ReadCreatedManagerUidIfPresent();
        if (!createdRead.Succeeded)
        {
            return SelectionResults.Failure<int>(
                createdRead.Error ?? "The created manager UID is unavailable or invalid.");
        }

        if (!createdRead.Value.HasValue)
        {
            return SelectionResults.Failure<int>("The created manager UID is unavailable or invalid.");
        }

        if (createdRead.Value.Value == originalUid)
        {
            return SelectionResults.Failure<int>(
                "The created manager UID equals the original person UID.");
        }

        return SelectionResults.Success(createdRead.Value.Value);
    }

    private bool TryReadText(string member, out string? value, out string? error)
    {
        var read = _interop.ReadManagerPersonaMember(member);
        if (!read.Succeeded || read.Value is null)
        {
            value = null;
            error = read.Error ?? $"Manager persona member '{member}' is unavailable.";
            return false;
        }

        if (read.Value is InteropNullValue)
        {
            value = null;
            error = $"Manager persona member '{member}' is missing.";
            return false;
        }

        if (read.Value is not InteropStringValue stringValue)
        {
            value = null;
            error = $"Manager persona member '{member}' is not text.";
            return false;
        }

        value = stringValue.Value;
        error = null;
        return true;
    }
}
