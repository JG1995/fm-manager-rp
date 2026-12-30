using System;
using System.Collections.Generic;
using FmManagerRp.Core.Compatibility;

namespace FmManagerRp.Adapter.Selection;

public sealed class SelectionContractCatalog
{
    // Captured from the installed FM 27.2.1+2536568 interop metadata: DatabaseTableType,
    // UiRecordID, ActionID, InteropEventIDs, and the runtime property lists of
    // PersonReference, PersonSearchReference, and ManagerPersonaReference.
    public const int CurrentVersion = 1;
    public const string CurrentGameBuild = "27.2.1+2536568";

    private static readonly SelectionContract CurrentContract = BuildCurrentContract();

    public static SelectionContract Current => CurrentContract;

    public static SelectionContractResolution Resolve(string? gameBuild, IReadOnlyCollection<string>? resolvedMembers)
    {
        var gate = new CompatibilityGate(CurrentContract.Compatibility);
        var compatibility = gate.Evaluate(gameBuild, resolvedMembers);
        return compatibility.IsSupported
            ? SelectionContractResolution.Supported(CurrentContract)
            : SelectionContractResolution.Unsupported(compatibility.Reasons);
    }

    private static SelectionContract BuildCurrentContract()
    {
        // Column names serialized by FM27's CareerStatsPerSeason and JobHistory tables.
        var playingLayout = new HistoryEntryLayout(
            YearMember: "year",
            ClubMember: "team",
            DivisionMember: "division",
            AppearancesMember: "total-apps",
            GoalsMember: "goals");
        var nonPlayingLayout = new NonPlayingHistoryEntryLayout(
            YearMember: "year",
            RoleMember: "position",
            ClubMember: "team");
        var layout = new SelectionLayout(
            PersonRecordKind: 1,
            PersonSearchRecordId: 73,
            DatabaseRecordId: 28,
            PersonFilterRecordId: 72,
            SearchResultsMember: "PersonList",
            SearchCountMember: "PersonListCount",
            SearchFilterMember: "PersonFilter",
            SearchIsShortlistMember: "PersonSearchIsShortlist",
            SearchManagerKey: "Hhum",
            SearchTeamKey: "Ttea",
            PersonUidMember: "UID",
            PersonNameMember: "Name",
            PersonSurnameMember: "Surname",
            PersonInitialSurnameMember: "InitialSurname",
            PersonHasCommonNameMember: "HasCommonName",
            PersonHasNicknameMember: "HasNickname",
            PersonGenderMember: "Gender",
            PersonPlayingHistoryMember: "CareerStatsPerSeason",
            PersonNonPlayingHistoryMember: "JobHistory",
            PlayingHistoryLayout: playingLayout,
            NonPlayingHistoryLayout: nonPlayingLayout,
            ManagerPersonaUidMember: "UID",
            ManagerFirstNameMember: "FirstName",
            ManagerSecondNameMember: "SecondName",
            ManagerGenderMember: "Gender",
            ManagerPastFootballCareerMember: "PastFootballCareer",
            ManagerPastNonFootballCareerJobAreaMember: "PastNonFootballCareerJobArea",
            ManagerPastNonFootballCareerJobTypeMember: "PastNonFootballCareerJobType",
            ManagerPastNonFootballCareerJobRenownMember: "PastNonFootballCareerJobRenown",
            ManagerCoachingQualificationBadgeIdMember: "CoachingQualificationBadgeID",
            ManagerReputationMember: "Reputation",
            GeneratedMember: "IsVirtual",
            NewgenMember: "Regenerated",
            HumanManagedMember: "IsHuman",
            RetiredMember: "IsRetired");

        var requiredMembers = new List<string>
        {
            "FM.UI.PersonReference",
            "FM.UI.PersonReference." + layout.PersonUidMember,
            "FM.UI.PersonReference." + layout.PersonNameMember,
            "FM.UI.PersonReference." + layout.PersonSurnameMember,
            "FM.UI.PersonReference." + layout.PersonInitialSurnameMember,
            "FM.UI.PersonReference." + layout.PersonHasCommonNameMember,
            "FM.UI.PersonReference." + layout.PersonHasNicknameMember,
            "FM.UI.PersonReference." + layout.PersonGenderMember,
            "FM.UI.PersonReference." + layout.PersonPlayingHistoryMember,
            "FM.UI.PersonReference." + layout.PersonNonPlayingHistoryMember,
            "FM.UI.PersonReference." + layout.GeneratedMember,
            "FM.UI.PersonReference." + layout.NewgenMember,
            "FM.UI.PersonReference." + layout.HumanManagedMember,
            "FM.UI.PersonReference." + layout.RetiredMember,
            "FM.UI.CareerStatsReference",
            "FM.UI.JobHistoryReference",
            "FM.UI.PersonSearchReference",
            "FM.UI.PersonSearchReference." + layout.SearchResultsMember,
            "FM.UI.PersonSearchReference." + layout.SearchCountMember,
            "FM.UI.PersonSearchReference." + layout.SearchFilterMember,
            "FM.UI.PersonSearchReference." + layout.SearchIsShortlistMember,
            "FM.UI.ManagerPersonaReference",
            "FM.UI.ManagerPersonaReference." + layout.ManagerPersonaUidMember,
            "FM.UI.ManagerPersonaReference." + layout.ManagerFirstNameMember,
            "FM.UI.ManagerPersonaReference." + layout.ManagerSecondNameMember,
            "FM.UI.ManagerPersonaReference." + layout.ManagerGenderMember,
            "FM.UI.ManagerPersonaReference." + layout.ManagerPastFootballCareerMember,
            "FM.UI.ManagerPersonaReference." + layout.ManagerPastNonFootballCareerJobAreaMember,
            "FM.UI.ManagerPersonaReference." + layout.ManagerPastNonFootballCareerJobTypeMember,
            "FM.UI.ManagerPersonaReference." + layout.ManagerPastNonFootballCareerJobRenownMember,
            "FM.UI.ManagerPersonaReference." + layout.ManagerCoachingQualificationBadgeIdMember,
            "FM.UI.ManagerPersonaReference." + layout.ManagerReputationMember,
            "FM.UI.ManagerPersonaModule",
            "FM.UI.GameReference",
            "FM.UI.DatabaseTableType.Person",
            "FM.UI.DatabaseTableType.PlayingHistory",
            "FM.UI.DatabaseTableType.NonPlayingHistory",
            "FM.GamePlugin.ActionID.HumanEditManager",
            "FM.GamePlugin.InteropEventIDs.EventFmxAddManager",
            "FM.GamePlugin.InteropEventIDs.EventFmxNewGameCreated",
            "FM.GamePlugin.UiRecordID.PersonSearch",
            "FM.GamePlugin.UiRecordID.PersonFilter",
            "FM.GamePlugin.UiRecordID.DatabaseRecord",
        };

        var profile = new CompatibilityProfile(new[] { CurrentGameBuild }, requiredMembers);
        return new SelectionContract(CurrentVersion, CurrentGameBuild, profile, layout);
    }
}
