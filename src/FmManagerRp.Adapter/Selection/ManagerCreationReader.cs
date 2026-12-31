using System;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Core.Creation;

namespace FmManagerRp.Adapter.Selection;

public sealed record ManagerPersonaSnapshot(
    int PersonaUid,
    string FirstName,
    string SecondName,
    int? Gender = null,
    int? PastFootballCareer = null,
    int? PastNonFootballCareerJobArea = null,
    int? PastNonFootballCareerJobType = null,
    int? PastNonFootballCareerJobRenown = null,
    int? CoachingQualificationBadgeId = null,
    int? Reputation = null);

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
            || !TryReadText(layout.ManagerSecondNameMember, out var secondName, out error)
            || !TryReadInt(layout.ManagerGenderMember, out var gender, out error)
            || !TryReadInt(layout.ManagerPastFootballCareerMember, out var pastFootballCareer, out error)
            || !TryReadInt(layout.ManagerPastNonFootballCareerJobAreaMember, out var jobArea, out error)
            || !TryReadInt(layout.ManagerPastNonFootballCareerJobTypeMember, out var jobType, out error)
            || !TryReadInt(layout.ManagerPastNonFootballCareerJobRenownMember, out var jobRenown, out error)
            || !TryReadInt(layout.ManagerCoachingQualificationBadgeIdMember, out var badgeId, out error)
            || !TryReadInt(layout.ManagerReputationMember, out var reputation, out error))
        {
            return SelectionResults.Failure<ManagerPersonaSnapshot>(error!);
        }

        return SelectionResults.Success(new ManagerPersonaSnapshot(
            (int)uidValue.Value,
            firstName!,
            secondName!,
            gender,
            pastFootballCareer,
            jobArea,
            jobType,
            jobRenown,
            badgeId,
            reputation));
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

        if (read.Value is InteropInvalidValue invalid)
        {
            return CreatedManagerUidReadResult.Unreadable(invalid.Error);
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

    private bool TryReadText(string member, out string? value, out string? error)
    {
        var read = _interop.ReadManagerPersonaMember(member);
        if (!read.Succeeded || read.Value is null)
        {
            value = null;
            error = read.Error ?? $"Manager persona member '{member}' is unavailable.";
            return false;
        }

        if (read.Value is InteropInvalidValue invalid)
        {
            value = null;
            error = invalid.Error;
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

    private bool TryReadInt(string member, out int? value, out string? error)
    {
        var read = _interop.ReadManagerPersonaMember(member);
        if (!read.Succeeded || read.Value is null)
        {
            value = null;
            error = read.Error ?? $"Manager persona member '{member}' is unavailable.";
            return false;
        }

        if (read.Value is InteropInvalidValue invalid)
        {
            value = null;
            error = invalid.Error;
            return false;
        }

        if (read.Value is InteropNullValue)
        {
            value = null;
            error = $"Manager persona member '{member}' is missing.";
            return false;
        }

        if (read.Value is not InteropIntegerValue integerValue
            || integerValue.Value < int.MinValue
            || integerValue.Value > int.MaxValue)
        {
            value = null;
            error = $"Manager persona member '{member}' is not an integer.";
            return false;
        }

        value = (int)integerValue.Value;
        error = null;
        return true;
    }
}
