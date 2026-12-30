using System;
using System.Collections.Generic;
using FmManagerRp.Core.Compatibility;

namespace FmManagerRp.Adapter.Selection;

public sealed record HistoryEntryLayout(
    string YearMember,
    string ClubMember,
    string DivisionMember,
    string AppearancesMember,
    string GoalsMember);

public sealed record NonPlayingHistoryEntryLayout(
    string YearMember,
    string RoleMember,
    string ClubMember);

public sealed record SelectionLayout(
    int PersonRecordKind,
    int PersonSearchRecordId,
    int DatabaseRecordId,
    int PersonFilterRecordId,
    string SearchResultsMember,
    string SearchCountMember,
    string SearchFilterMember,
    string SearchIsShortlistMember,
    string SearchManagerKey,
    string SearchTeamKey,
    string PersonUidMember,
    string FirstNameMember,
    string SecondNameMember,
    string CommonNameMember,
    string PlayingHistoryMember,
    string NonPlayingHistoryMember,
    HistoryEntryLayout PlayingHistoryLayout,
    NonPlayingHistoryEntryLayout NonPlayingHistoryLayout,
    string ManagerPersonaUidMember,
    string ManagerFirstNameMember,
    string ManagerSecondNameMember,
    string GeneratedMember,
    string NewgenMember,
    string HumanManagedMember,
    string RetiredMember);

public sealed record SelectionContract(
    int Version,
    string GameBuild,
    CompatibilityProfile Compatibility,
    SelectionLayout Layout);

public sealed record SelectionContractResolution(bool IsSupported, SelectionContract? Contract, IReadOnlyList<string> Reasons)
{
    public static SelectionContractResolution Supported(SelectionContract contract) =>
        new(true, contract, Array.Empty<string>());

    public static SelectionContractResolution Unsupported(IReadOnlyList<string> reasons) =>
        new(false, null, reasons);
}
