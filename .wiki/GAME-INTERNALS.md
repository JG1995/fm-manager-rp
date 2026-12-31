# FM27 Game Internals

> Authority: This document owns the facts about Football Manager 27 that the plugin's interop depends on: which objects, properties, events and UI assets exist, how they are addressed, and how each fact was established. It does not own the plugin's design (see [ARCHITECTURE.md](./ARCHITECTURE.md)) or requirements (see [PRD.md](./PRD.md)).

Every fact states how it was established. **Live** means observed in a running game. **Static** means read from the installed game's files without running it. **Inferred** means a conclusion from static facts that a running game has not confirmed. Facts are tied to a game build; re-check them after a game update.

**Build:** Steam FM27 `27.2.1.2536568` (`game_plugin.dll` product version `27.2.1+2536568`), Unity `6000.3.18f1`, IL2CPP metadata v39, BepInEx `6.0.0-be.793`. Static analysis dated 2026-12-31.

## How the game is put together

- `fm.exe` is a Unity IL2CPP player. `GameAssembly.dll` holds the managed UI layer; `fm_Data/Plugins/x86_64/game_plugin.dll` is the native simulation core. The UI is data-driven: UI Toolkit assets bind to named properties of *references* and fire numbered events. (Static; also the sibling project `fm27-sensible-shortlists`.)
- BepInEx generates Il2CppInterop wrapper assemblies in `BepInEx/interop/`. The plugin resolves every type and member it uses from them by name at run time, and `InstalledGameInteropTests` checks every lookup against an installed game without starting it.

## The interop subsystem

`FM.GamePlugin.GameInteropSubsystem` is the queue between UI and core. (Static signatures; call sequences Live in `fm-valuescout` and `fm27-sensible-shortlists`.)

| Purpose | Call |
| --- | --- |
| Tick | `ProcessReplies()` runs once a frame on the main thread. Build 27.2 removed the older `Tick`. A Harmony postfix on it is the plugin's main-thread tick. |
| Read a property | `AddNode(key, Bindings.RootKey, property)`, `AddData(slot)`, `SetTarget(key, slot)`, `OpenChannel(reference, property, key)`. Without a node FM never answers. |
| Receive values | `FM.UI.InteropDataHandler.OnChannelDataChanged(keys, generations, values, sizes)`; a Harmony prefix bound to `keys` and `values` sees every batch. FM's own handler drops keys it did not open. |
| Write through a channel | On an open channel: `SetData(slot, value)` then `UpdateChannelData(key, value)`. |
| Release | `CloseChannel(key)`, `ReleaseData(slot)`, `RemoveNode(key)`. |
| Send an event | `SendEvent(uint eventID, InteropReference objectTo, TypedValue data)`. |

- FM answers a channel several times and the first answer can be null; a read takes the last value after the channel goes quiet. (Live, ValueScout.)
- Values are pooled and reused after the handler returns; copy them inside the hook. (Live.)
- Il2CppInterop's `ReadOnlySpan<T>` indexer is broken; the key span is read from the boxed object: element pointer at `+0x10`, length at `+0x18`. (Live, ValueScout.)
- Hooking a method whose blittable struct parameter is followed by an object crashed FM (`SetData`). Hooks on `ProcessReplies`, `OnChannelDataChanged`, `SendEvent` and `OpenChannel` are safe; calling the struct methods is fine. (Live, ValueScout.)
- Channel keys of the plugin: `0x464D5250_00000000 | counter`. Data slots: version 1, indexes 60,000 to 89,999 (FM's UI stays below 10,000; ValueScout's bridge uses 50,000 to 59,999).

## References and properties

- A reference is a class deriving from `SI.Interop.InteropReference` plus a list of `(key, value)` pairs; keys are four-character codes stored big-endian. `110 ` is the kind (`FM.GamePlugin.UiRecordID`): Game 54, DatabaseRecord 28, Search 98, SearchResult 99, AddUserEditSession 2, PersonSearch 73, DbSummaryNation 35. `Guid` is the session and is attached by the native core; managed code never sets it. `dref` is `(DatabaseTableType << 24) | index`. (Static.)
- `DatabaseTableType`: Person 1, City 2, Club 3, Nation 10, Team 24, Comp 25. (Static.)
- A property has a name and a number; the mapping is global and 1:1 (9,421 properties in this build). An object lists its own properties with the virtual `GetProperties(List<PropertyID>)`, and `PropertyID.ToString()` prints `Name:number`. The plugin looks names up this way and never hardcodes numbers. (Static; the lookup Live in Sensible Shortlists.)
- `GetPropertyDescriptionInternal` is stripped and returns an empty string. (Static.)
- `FM.UI.GameReference.Instance` is the running game's reference. (Static.)

- **Not every reference class is built from pairs.** Of the 162 reference classes in `FM.UI`, 153 have a constructor that takes the list of pairs. Five are FM's own single objects with only a parameterless constructor and a static `Instance`: `GameReference`, `ApplicationReference`, `MultiplayerReference`, `StaticStringReference` and `StoreReference`. A channel on one of them is opened on that instance. `GameReference.Instance` exists from the main menu on, before any career. (Static, scan of the interop assembly. Live on 2026-12-31: building a `GameReference` from its pairs failed, and with it every read of the game.)

### Text carries links

A string FM hands over is plain text with links to its records woven in: the character `0x01`, base64 data, `0x02`, the visible text, `0x01`. The data is a small binary record: the linked record's own pairs (`110 `, `Guid`, `dref`) under the key `111 `, two flags, and a `hint` such as "Click to view Mauricio Roberto Pochettino's profile". A person's `Name` and `Surname`, a club's and a nation's `Name` and a search result's `Name` each arrive as one such link, so the visible text has to be taken out before a name is compared or shown. `JobString` arrives plain. (Live, trace of 2026-12-31; the format was first established live by Sensible Shortlists.)

**"Nothing here" has its own value.** Where a property points at no object, such as the club of a person without one, FM answers with a value of the type `SI.Bindable.NullReference` instead of a null. (Live, trace of 2026-12-31.)

### The record index is not the unique id

- `dref`'s index is a person's position in the career's people table. It is **not** the database unique id, and it is **not** the index in the base database files: careers re-index people. Measured on three saves: 0 of 97,447, 266,308 and 219,991 shared people keep their base index. (Static, save files.)
- Within one career the index is stable across saves: 509,585 of 509,585 people kept theirs between two saves of one career. (Static.)
- The unique id is the property `UniqueId` (`unid`). People created at career start, including the human manager and every editor-data person, get unique ids above the base database maximum, so a high unique id does not mean "generated". (Static.)
- Consequence: a person is addressed by index for reads, identified by `UniqueId`, and every use of a stored index re-reads `UniqueId` first.

## Game-level properties (`GameReference`, 134 properties)

`Search` → `SearchReference`. `GameCurrentManager` → the human manager's `PersonReference`. `IsOnlineGame` and `IsFantasyDraftGame` (bool) say what kind of game it is; the wrapper class declares no members for properties, so these two names are checked against the property table at run time and not by the installed-game tests. `GameAddManager` → `AddUserEditSessionReference` (the native add-manager session). Also `GameManagers`, `HumanInitialised`, `SettingUpManager`, `PossibleNationalities`, `PossibleOtherNationalities`, `CityList`, `CurrentGameDate`. (Static.)

## Searching people

- `SearchReference` (18 properties): `Name` is the search text; `PersonList`, `Results`, `Clubs`, `Nations`, `Competitions`, `Stadiums` are result lists; `SearchIsFinished` is a boolean. (Static.)
- FM's own global search card binds its text box to `game.search.name`, its people table to `game.Search.PersonList`, its quick list to `game.Search.Results` and a spinner to `game.search.searchisfinished`. No event is sent when the user types; the text reaches the core through the bound property. `EventFmxSearchReset` (1634760547), sent to the search reference, clears it. (Static, UI bundles.)
- Every result list holds `SearchResultReference`s (14 properties): `Name`, `Age`, `JobString`, `Nation`, `Description`, `DatabaseRecordType` (1 = person), `RowData` (the person's `PersonReference`) and `LinkedRecord`. The generated tables type `LinkedRecord` and `Nation` as search results themselves, so the plugin takes the person from whichever of `RowData`, `LinkedRecord` or the row addresses a people-table record, and asks a name of whatever reference arrives. (Static.)
- The search hangs off the game, not off a human manager. A manager's `PersonSearchReference` (player search, shortlists) needs `Hhum` and `Ttea` pairs and answers null without a manager. (Static; the null answer Live on 2026-12-30.)
- **The search's reference carries the career's session (Live, 2026-12-31).** Without a career, at the main menu and in Manager Profiles, `game.Search` answers `SearchReference[110 :98, Guid:0, fzsr:1, type:0]` and channels on it stay completely silent. In a new career, before any manager exists, it answers the same reference with the session in `Guid` (the number the add-manager session's reference carries too), and the search works.
- **How a search runs (Live, 2026-12-31).** Opening the three channels is answered at once: `Name` empty, `PersonList` an empty list, `SearchIsFinished` true. After a text is written to `Name`, FM sends `SearchIsFinished` false and then the list again and again as it grows, one more row each time, until the full list and `SearchIsFinished` true. "poch" found 976 people in 0.34 seconds; the plugin's whole search, with forty rows and their names read, took 1.4 seconds. A row's `RowData` is the person's `PersonReference` with the row's own `dref`; `Nation` is a search result carrying the nation's `dref`; `LinkedRecord` is the person's club as a search result, or a `dref` of -8388609 when there is none.

## People (`PersonReference`, 1,320 properties)

| Need | Property | Notes |
| --- | --- | --- |
| Identity | `UniqueId` (int), `Name` (display name), `Surname`, `SurnameIncludesFirstName`, `HasNickname` | There is no first-name, common-name or full-name property. `HasCommonName` existed in November's build and is gone. |
| Birth | `DateOfBirth`, `Age`, `CityOfBirth` → `CityReference`, `NationOfBirth` → `NationReference` | |
| Nationality | `Nation`, `SecondNationalityReference` → `NationReference` | |
| Gender | `Gender` (same property as the persona's), `IsPersonFemale` (bool) | |
| Kind | `IsPlayer`, `IsNonPlayer`, `IsAgent`, `IsVirtual`, `Regenerated`, `IsRetired` (bool); `IsHuman`, `IsCurrentHuman`, `IsJournalist` | |
| Role | `JobString`, `Club` → `ClubReference`, `Team` → `TeamReference` | |
| Playing history | `CareerStatsPerSeason` (per season), `HistorySummaryByTeam` (per team) | The first is declared on the player facet, the second on the non-player facet: a staff member who used to play may answer only the second. |
| Non-playing history | `StaffHistory` (the job list), `JobHistory` (a manager's per-season record: position, trophies), `ManagerHistory` (timeline) | Non-player facet. |

`FM.UI.JobReference`, the history row classes and the career-stats classes derive from `Il2CppSystem.Object`, not from `InteropReference`: they describe records, so a job or a history row reaches the plugin as a record with named members, not as a reference to ask. The generated table declares `CareerStatsPerSeason` as a string although FM's career table binds it as a list of rows; the plugin expects the list and reports the history as unreadable otherwise. (Static.)

Row shapes, and which list carries which row class (Static, from each list's table factory and UXML binding):

- `CareerStatsPerSeason` → `CareerStatsFullReference`: `SeasonYear`, `SeasonYearLong`, `Team`, `Division`, `Nation`, `Name`, `Appearances`, `Goals`, `Assists`, `CleanSheets`, `Conceded`, `PlayerOfTheMatchAwards`, `Fee`, `GuaranteedFee`, `PotentialFee`, `SeasonTransferInfo`, `SeasonStats`, `SeasonStatLeagueOnly`.
- `HistorySummaryByTeam` → `HistorySummaryReference`: `SeasonYear`, `SeasonYearLong`, `Team`, `Name`, `Appearances`, `Goals`, `Assists`, `CleanSheets`, `Conceded`, `PlayerOfTheMatchAwards`.
- `StaffHistory` → `StaffHistoryReference`: `Team`, `StartDate`, `EndDate`, `DateYearsRange`, `DateYearsRangeShort`, `ContextJob` (a `JobReference`: `JobString`, `JobType`, `SortValue`, `Team`).
- `JobHistory` → `JobHistoryReference`: `ManagerHistoryYear`, `ManagerHistoryTeam`, `ManagerHistoryLeague`, `ManagerHistoryPosition`, `ManagerHistoryAwards`, `ManagerHistoryTrophies`, `SortValue`.

Live on 2026-12-31, for a manager who used to play: `CareerStatsPerSeason` (20 rows), `StaffHistory` (13), `HistorySummaryByTeam` (5) and `JobHistory` (30) each arrive as a list of records with the members above, references for team, division and nation, and FM's date value for `StartDate` and `EndDate`; `ManagerHistory` was an empty list. `DateOfBirth` and those dates arrive as `FM.GamePlugin.GameDate`, which FM prints as `GameDate { Data1 = N, Type = FmdateSiDate }`: the year is `N >> 17` and the day of the year, counted from one, the nine bits above bit 8 (258489856 is 2 March 1972, the person's date of birth). A day of zero is a date with only a year, as on the start of a job.

The rows carry less than FM stores: a stored playing-history row also has on-loan, youth-team, joined and left dates, which no row class exposes. Which of the lists a given kind of person answers is not established (see the open points).

## Manager creation

- Screen order of a new career (Live, 2026-12-30): `GameCreationStartJourneyScreen`, `GameCreationAdvancedSetupScreen`, `GameCreationLoadDataBaseDialogScreen`, `GameCreationAdvancedSetupChooseTeamScreen`, `GameCreationManagerSelectionScreen`, `ManagerCreationScreen` (appearance), the persona screens, `AddManagerStartGamePanel`.
- **FM reserves the manager's record before the manager exists (Live, 2026-12-31).** From the moment manager creation opens in a new career, `GameCurrentManager` answers a person record that has a unique id (2002116145 in that run, in the range of people made at career start) and an empty `Name` and `Surname`. "No manager yet" is therefore this unnamed record, not an empty answer; the record gets its names when the manager is added.
- **Manager Profiles is the same screens without a career (Live, 2026-12-31).** The main menu's Manager Profiles option opens `GameCreationManagerSelectionScreen` and the persona screens with no create-game event and no database. In a new career the order is: create-game event (5), the database load, an event to the add-manager session, and only then manager creation, with the database loaded.
- The persona is a UI-side record, `FM.UI.ManagerPersonaReference` (a `DynamicReferenceWithNotify`), created by `FM.UI.ManagerPersonaModule.OpenManagerPersonaEditPanel`, held in its `m_managerPersonaReference` and bound in the persona screens as `manager`. Nothing reaches the native core until the summary screen's Next. (Static.)
- The persona wizard is three stepped screens. Details: 1 `ManagerPersonaNameStep`, 2 `ManagerPersonaNationStep`, 3 `ManagerPersonaFavouriteClubStep`. Background: football career, reputation, coaching badge. Management style: coaching, mental. Each step is instantiated by index; FM rebuilds it when the user navigates. (Static.)
- Persona properties (43): `FirstName`, `SecondName`, `MiddleName`, `PreferredFirstName`, `PreferredSecondName`, `Gender`, `DateOfBirth`, `CityOfBirth`, `NationOfBirth`, `SecondNationality`, `ThirdNationality`, `Language1`–`Language6`, `FavouriteClub`, `OtherFavouriteClub1`–`3`, `PastFootballCareer`, `PastNonFootballCareerJobArea`/`Type`/`Renown`, `CoachingQualificationBadgeID`, `Reputation`, and the coaching and mental attributes. (Static.)
- `DateOfBirth`, `Gender`, `CityOfBirth` and `NationOfBirth` are the same global properties on a person and on the persona. The persona screens bind the nationalities as `DbSummaryNation` references and read a `unid` pair from them when the manager is added; the city accepts a `CityReference`. (Static.)
- **The wizard tracks filled fields apart from the record.** Each step's Next button is enabled by panel counters (`NameMandatoryFieldsSelected` needs 3: first name, last name, pronouns; `NationMandatoryFieldsSelected` needs 3: nationality, city, first language), and only the controls' own events update them (`ManagerPersonaModule.OnCheckMandatoryField`, `OnCheckMandatoryRadioGroup`, `OnCheckMandatoryDropdown` through `UpdateMandatoryFields`). Writing the record with `InsertOrAssignWithNotify` shows a value but leaves Next disabled. (Static, disassembly.)
- So a field is filled by driving FM's own control (Static, disassembly):
  - Name boxes: `SI.Bindable.BindableTextEditBox.SetValue(string)` writes the bound field, shows the text and queues the box's text-changed events. The boxes are the elements named `Box` under `first-name-template` and `last-name-template`. `first-name-template` exists in `ManagerPersonaNameStep` and in `ManagerPersonaNameStep_EditMode` (the same step opened from the summary's edit tile) and nowhere else, so it tells that a Name step is on screen; `NavButtonsRemapper` exists only in the first of the two. A box keeps its text in `m_textField`, filters input (`InputFilter` 3) and caps the length (24 for the first name, 37 for the last).
  - Pronouns: `SI.Bindable.SIRadioGroup.SelectValue(index, notify: true, isInitialSelection: false, forceBinding: false)` under the element named `pronouns`. Index 0 is He/Him, 1 is She/Her; `manager.Gender` holds that int.
  - Date of birth: the `FM.UI.Widgets.DateSelectorWidget` named `DateSelectorWidget` holds its binding key (`m_bindingKey`) and binding subsystem (`m_bindings`); the value is an `FM.GamePlugin.GameDate` (`uint`: `year << 17 | dayOfYear << 8 | slot`). It is not a mandatory field.
- Nationalities are rows of `PossibleNationalities` (`DbSummaryNationReference`, kind 35, carrying a `unid` pair), languages `DbSummaryLanguageReference` (kind 34). City of birth is a `DbSummaryCityReference` (kind 30) before the game has started and a `CityReference` after. Which of the two branches a new career's manager creation runs in, and the full pair list of those references, are not established, so the plugin does not write them. (Static; open.)
- The summary screen's Next sends `EventStoreManagerProfile` (1903322219) with the persona record as data, to `SetupGame` before the game has started and to `game.GameAddManager` after. (Static.)
- Events (`FM.GamePlugin.InteropEventIDs`): `EventFmxAddManagerEditSession` 66 opens the native session; `EventFmxAddManager` 65 adds the manager, sent with the session as target and no data by `FM.UI.SessionHandlerModule` when the loading screen's continue button raises `NewGameCreatedEvent`, and by `AddManagerStartGamePanel`'s buttons; `EventFmxAbortAddManager` 67 aborts; `EventFmxCreateGame` 5; `EventFmxLoadGame` 8; `EventFmxLoadedSaveGame` 10; `EventFmxContinueGame` 13. These are the only managed senders of 65, 66 and 67 apart from a lobby handler. (Static, disassembly.) In an Advanced Setup career, `EventFmxCreateGame` (5) goes to `SetupGameReference` when the database starts loading, before manager creation opens. (Live, trace of 2026-12-31.)
- UI layers: `PanelManager` keeps several UI documents, each with one element per layer under its root, named after the layer; modal dialogs are children of the element named `ModalDialog` of their document. A screen is therefore looked for in every document, and a dialog for it goes on that document's modal layer. (Static.)
- **A layer that holds no panel is not displayed.** `PanelManager.DeactivateLayerUIDocIfEmpty` sets the layer root's `style.display` to `None` when its child count is zero, and `AttachToLayer` sets it back to `Flex` when it adds a panel. Whatever a plugin adds to a layer is therefore invisible unless the plugin shows the layer itself, and it hides the layer again when it removes the last child, as FM does. (Static, disassembly. Live on 2026-12-31: a dialog added to the hidden `ModalDialog` layer was never drawn.)
- FM's classes for a modal: backdrop `sipopup-container`; card `notifications-modal-dialog-default-default`; title `heading-md`; body `body-md global-text-primary`; list rows `list-popup__item`; button row `notifications-modal-dialog-actions-default-type-confirm row-direction-normal`; buttons `buttons-button-secondary-default` / `buttons-button-primary-default` with a label `label-md global-text-primary`. All style by class, so they work on plain elements; only the primary button's gradient needs FM's `SIGradient` child. (Static, USS.)
- **FM's button (`SI.Bindable.SIButton`).** Its constructor installs FM's own clickable (`SI.UI.SIClickable`), whose handler calls the button's `OnClick` event (`Action<EventBase>`; `AddCustomClickableAction` adds to the same event) and then the button's FM events. Unity's `Button.clicked` is raised too (`Clickable.Invoke` calls both), but FM lets the keyboard focus a button only while it has FM events or an `OnClick` handler (`UpdateFocusableValue`), and enables it from its binder's state (`IsInteractable`: bound and not pending). A button a plugin creates therefore subscribes `OnClick`. (Static, disassembly.)
- A highlighted list row: `list-popup__item` styles only the `:hover`, `:selected` and `:active` pseudo-states and has no selected class; `virtualised-list__item--selected` is FM's class for a selected row. A text field: FM does not restyle a bare Unity text field beyond caret and border, so it would show Unity's light grey box; FM's edit-box look comes from `inputs-text-field-default-default-validation-default` on the field and `bindableeditbox` on its `#unity-text-input`. Spacing comes from utility classes such as `padding-global-padding-huge` and `margin-bottom-global-gap-regular`. (Static, USS.)

## Actions, retirement and history writes

Established by a static study of the managed assemblies, the UI bundles, `game_plugin.dll` (it keeps MSVC RTTI, so native classes have names) and the editor format FM ships in `shared/data/editor.fmf`.

- **How FM performs an action.** A button or menu entry raises `GenericActionEvent`; `FM.Game.PluginContextActionsModule.HandleActionEvent` shows a confirm dialog when the action's data carries a `WvSj` record, and otherwise ends in `GameInteropSubsystem.SendEvent(44 /* EventFmxDoAction */, ActionReference{'110 ' = 1, 'acid' = <ActionID>}, record)`. The record names the acting human under `Hhum` and the target under `dref`. Which actions are offered comes from the core: an `ActionReference` answers `Items` and `HasItems`, each item with `ID`, `Event`, `ActionData`, `Disabled` and `Hint`. (Static; the send shape is live-proven in ValueScout.) How a plugin asks for an action's availability is not established: the property takes contexts, and how contexts travel on a channel is unknown.
- **`ActionID.PersonRetire` (1299075670) is the human manager's own "Retire".** FM offers it in the "Human Options" group next to the resign actions, and its only button is on the manager's own contract card (`MyContractBlock`). The native class is `RETIRE_ACTION : COMMON_RESIGN_RETIRE_ACTION`; its availability check passes only when the target is the acting human's own record, and its server handler never reads the target: it retires the human named by `Hhum`, falling back to the session's own human. **The plugin must never send it**: with the player's manager as the acting human it would retire the player's manager, and with another person as the acting human it does nothing. (Static.)
- **Nothing retires another person on demand.** No action or event does; `EventFmxGlobalDebugTestRetirements` has no handler in this build. The nearest mechanisms need the in-game editor: the editor field `Pslr` ("Retiring After Spell At Current Club", effect and timing unknown) and `PersonTerminateContract` (the person becomes unemployed, not retired). (Static.)
- **Nothing writes history in a running career.** History lives in the native tables `db::PLAYING_HISTORY` and `db::NON_PLAYING_HISTORY`. No action, event or edit session touches them; the server-side property write of a person accepts thirteen properties, none of them history; every history property is bound one-way in the UI. FM's editor format defines the history lists (`Plhs`, `Pnph`) but marks them pre-game-editor only, and the in-game editor's native code drops such fields, also when a field is asked for by id. The persona's football-career fields are single levels, not rows. (Static.)
- **FM has no "become an existing person".** The manager-selection screen of game creation lists the user's saved manager profiles (`SetupGame.ManagerList`, persona records) and "create new"; `GameCreationPersonLookupData` is the key of the notable people shown on team selection. The human is always a new `db::HUMAN_NON_PLAYER`. (Static.)
- **The in-game editor** is data-driven: `PersonReference.Editor` → `EditorReference` with sections and fields (`EditorFieldReference`), a value written through the two-way binding of a field's `PropertyValue`, list rows through `EventFmxAddRow` and its siblings. It is available only when the add-on is unlocked (`GameReference.InGameEditorAvailable`), and every editor write and every action of the editor group tests that flag natively. For a person it offers details (names, date of birth, `Pslr`), attributes, nationality, relationships, languages and contracts. (Static.)
- `PersonKeepRetiredPersonData` (1683049067) toggles "keep history after retirement" on any person (`dref` and `tick` in its data); `KeepHistoryAfterRetirement` is also a writable property. FM replaces a retired person's record by a reduced one over time unless it is set (Inferred). (Static.)

## Not yet confirmed in a running game

1. (Settled live on 2026-12-31: `game.Search` answers during a new career's manager creation, before a manager exists.) Whether the search needs a minimum text length; two letters work.
2. (Settled live for a manager who used to play, see "People".) Which history lists a pure player and a staff member who never played answer.
3. How FM composes a manager's display `Name` from the persona's name fields, and what `Name`/`Surname` hold for a person with a common name.
4. What FM's nationality and city dropdowns store in the persona (reference class and pairs), so the plugin can fill them too.
5. The event order from the last persona screen to `GameCurrentManager` answering.
6. How a dialog the plugin builds behaves: whether a standalone `SIButton` or `SIText` keeps its text once attached, whether the `ModalDialog` layer, once shown, covers the screen while FM has no panel of its own on it, whether focus lands in the search field on the first frame, and whether Enter and Escape still reach FM's own buttons behind the dialog (FM binds those to input actions, which stopping a key event does not touch).
7. Whether `ManagerPersonaNameStep_EditMode` can also be opened in a running career. The plugin refuses a selection once the career has a manager, so the action would answer with that refusal there.
8. Whether `IsOnlineGame` and `IsFantasyDraftGame` answer during manager creation. An unanswered one counts as "no"; one that cannot be read refuses the selection.
9. Which history lists each kind of person answers (an active player, a staff member who used to play, a staff member who never played, a retired person, the new manager), and whether a career's start adds a current-season row to a player's `CareerStatsPerSeason`.

The plugin's interop trace (`TraceInterop` in the plugin's BepInEx configuration) records the events, the persona record and the values read, so one traced manager creation settles all of them except the sixth and seventh, which are seen on screen. The ninth needs a preview of each kind of person with the trace on, which also asks the trace probes (`HistorySummaryByTeam`, `JobHistory`, `ManagerHistory`, `CareerStatsPerSeasonLeagueOnly`, `NationOfBirth`).

## How these facts were derived

1. Interop signatures: `ilspycmd -t <Type> BepInEx/interop/<Assembly>.dll`.
2. Property tables: the generated registration functions in `GameAssembly.dll` (`PropertyRegistration.Initialise` and each class's `GetPropertiesInternal`) run under an emulator; validated against live captures at 98 to 100 %.
3. UI bindings: UnityPy over `fm_Data/StreamingAssets/aa/StandaloneWindows64/ui-*.bundle`, reading each VisualTreeAsset's serialized binding paths and event contexts.
4. Record indexes: the `(index, uid, uid)` trailers of the people table in three career saves against `basic_people_db.dat`.
