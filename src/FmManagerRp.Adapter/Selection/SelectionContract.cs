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

/// <summary>
/// The FM27 interop members read by the existing-person selector. The names and record
/// identifiers are the installed FM 27.2.1+2536568 interop facts: PersonReference exposes
/// Name, Surname, InitialSurname, HasCommonName, HasNickname, Gender, CareerStatsPerSeason,
/// JobHistory, IsVirtual, Regenerated, IsHuman, and IsRetired; PersonSearchReference exposes
/// PersonList, PersonListCount, PersonFilter, and PersonSearchIsShortlist; ManagerPersonaReference
/// exposes UID, FirstName, SecondName, Gender, and its career-background fields.
/// </summary>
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
    string PersonNameMember,
    string PersonSurnameMember,
    string PersonInitialSurnameMember,
    string PersonHasCommonNameMember,
    string PersonHasNicknameMember,
    string PersonGenderMember,
    string PersonPlayingHistoryMember,
    string PersonNonPlayingHistoryMember,
    HistoryEntryLayout PlayingHistoryLayout,
    NonPlayingHistoryEntryLayout NonPlayingHistoryLayout,
    string ManagerPersonaUidMember,
    string ManagerFirstNameMember,
    string ManagerSecondNameMember,
    string ManagerGenderMember,
    string ManagerPastFootballCareerMember,
    string ManagerPastNonFootballCareerJobAreaMember,
    string ManagerPastNonFootballCareerJobTypeMember,
    string ManagerPastNonFootballCareerJobRenownMember,
    string ManagerCoachingQualificationBadgeIdMember,
    string ManagerReputationMember,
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
