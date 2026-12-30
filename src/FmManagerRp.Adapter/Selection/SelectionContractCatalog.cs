using System;
using System.Collections.Generic;
using FmManagerRp.Core.Compatibility;

namespace FmManagerRp.Adapter.Selection;

public sealed class SelectionContractCatalog
{
    // Contract facts come from the installed FM 27.2.1.2536568 interop metadata
    // (DatabaseTableType, UiRecordID, ActionID, InteropEventIDs) and existing FM27 research.
    // Live binding behavior must be confirmed by the later Build Order steps before relying on it.
    public const int CurrentVersion = 1;
    public const string CurrentGameBuild = "27.2.1.2536568";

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
        var playingLayout = new HistoryEntryLayout(
            YearMember: "Year",
            ClubMember: "Club",
            DivisionMember: "Division",
            AppearancesMember: "Appearances",
            GoalsMember: "Goals");
        var nonPlayingLayout = new NonPlayingHistoryEntryLayout(
            YearMember: "Year",
            RoleMember: "Role",
            ClubMember: "Club");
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
            FirstNameMember: "FirstName",
            SecondNameMember: "SecondName",
            CommonNameMember: "CommonName",
            PlayingHistoryMember: "PlayingHistory",
            NonPlayingHistoryMember: "NonPlayingHistory",
            PlayingHistoryLayout: playingLayout,
            NonPlayingHistoryLayout: nonPlayingLayout,
            ManagerPersonaUidMember: "UID",
            ManagerFirstNameMember: "FirstName",
            ManagerSecondNameMember: "SecondName",
            GeneratedMember: "IsGenerated",
            NewgenMember: "IsNewgen",
            HumanManagedMember: "IsHumanManaged",
            RetiredMember: "IsRetired");

        var requiredMembers = new[]
        {
            "FM.UI.PersonReference",
            "FM.UI.PersonReference.UID",
            "FM.UI.PersonReference." + layout.FirstNameMember,
            "FM.UI.PersonReference." + layout.SecondNameMember,
            "FM.UI.PersonReference." + layout.CommonNameMember,
            "FM.UI.PersonReference." + layout.PlayingHistoryMember,
            "FM.UI.PersonReference." + layout.NonPlayingHistoryMember,
            "FM.UI.PersonReference." + layout.GeneratedMember,
            "FM.UI.PersonReference." + layout.NewgenMember,
            "FM.UI.PersonReference." + layout.HumanManagedMember,
            "FM.UI.PersonReference." + layout.RetiredMember,
            "FM.UI.PersonSearchReference",
            "FM.UI.PersonSearchReference." + layout.SearchResultsMember,
            "FM.UI.PersonSearchReference." + layout.SearchCountMember,
            "FM.UI.PersonSearchReference." + layout.SearchFilterMember,
            "FM.UI.ManagerPersonaReference",
            "FM.UI.ManagerPersonaReference.UID",
            "FM.UI.ManagerPersonaReference." + layout.ManagerFirstNameMember,
            "FM.UI.ManagerPersonaReference." + layout.ManagerSecondNameMember,
            "FM.UI.ManagerPersonaModule",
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
