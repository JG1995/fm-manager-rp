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

### The record index is not the unique id

- `dref`'s index is a person's position in the career's people table. It is **not** the database unique id, and it is **not** the index in the base database files: careers re-index people. Measured on three saves: 0 of 97,447, 266,308 and 219,991 shared people keep their base index. (Static, save files.)
- Within one career the index is stable across saves: 509,585 of 509,585 people kept theirs between two saves of one career. (Static.)
- The unique id is the property `UniqueId` (`unid`). People created at career start, including the human manager and every editor-data person, get unique ids above the base database maximum, so a high unique id does not mean "generated". (Static.)
- Consequence: a person is addressed by index for reads, identified by `UniqueId`, and every use of a stored index re-reads `UniqueId` first.

## Game-level properties (`GameReference`, 134 properties)

`Search` → `SearchReference`. `GameCurrentManager` → the human manager's `PersonReference`. `GameAddManager` → `AddUserEditSessionReference` (the native add-manager session). Also `GameManagers`, `HumanInitialised`, `SettingUpManager`, `PossibleNationalities`, `PossibleOtherNationalities`, `CityList`, `CurrentGameDate`. (Static.)

## Searching people

- `SearchReference` (18 properties): `Name` is the search text; `PersonList`, `Results`, `Clubs`, `Nations`, `Competitions`, `Stadiums` are result lists; `SearchIsFinished` is a boolean. (Static.)
- FM's own global search card binds its text box to `game.search.name`, its people table to `game.Search.PersonList`, its quick list to `game.Search.Results` and a spinner to `game.search.searchisfinished`. No event is sent when the user types; the text reaches the core through the bound property. `EventFmxSearchReset` (1634760547), sent to the search reference, clears it. (Static, UI bundles.)
- Every result list holds `SearchResultReference`s (14 properties): `Name`, `Age`, `JobString`, `Nation`, `Description`, `DatabaseRecordType` (1 = person), `RowData` (the person's `PersonReference`) and `LinkedRecord`. The generated tables type `LinkedRecord` and `Nation` as search results themselves, so the plugin takes the person from whichever of `RowData`, `LinkedRecord` or the row addresses a people-table record, and asks a name of whatever reference arrives. (Static.)
- The search hangs off the game, not off a human manager. A manager's `PersonSearchReference` (player search, shortlists) needs `Hhum` and `Ttea` pairs and answers null without a manager. (Static; the null answer Live on 2026-12-30.)
- **Inferred, not yet Live:** that `game.Search` answers during manager creation, before a human manager exists. The database is loaded by then (`GameCreationLoadDataBaseDialogScreen` precedes manager creation; Live screen order).

## People (`PersonReference`, 1,320 properties)

| Need | Property | Notes |
| --- | --- | --- |
| Identity | `UniqueId` (int), `Name` (display name), `Surname`, `SurnameIncludesFirstName`, `HasNickname` | There is no first-name, common-name or full-name property. `HasCommonName` existed in November's build and is gone. |
| Birth | `DateOfBirth`, `Age`, `CityOfBirth` → `CityReference`, `NationOfBirth` → `NationReference` | |
| Nationality | `Nation`, `SecondNationalityReference` → `NationReference` | |
| Gender | `Gender` (same property as the persona's), `IsPersonFemale` (bool) | |
| Kind | `IsPlayer`, `IsNonPlayer`, `IsAgent`, `IsVirtual`, `Regenerated`, `IsRetired` (bool); `IsHuman`, `IsCurrentHuman`, `IsJournalist` | |
| Role | `JobString`, `Club` → `ClubReference`, `Team` → `TeamReference` | |
| Playing history | `CareerStatsPerSeason` | Player facet. |
| Non-playing history | `StaffHistory`, `JobHistory`, `ManagerHistory` | Non-player facet. |

`FM.UI.JobReference`, the history row classes and the career-stats classes derive from `Il2CppSystem.Object`, not from `InteropReference`: they describe records, so a job or a history row reaches the plugin as a record with named members, not as a reference to ask. The generated table declares `CareerStatsPerSeason` as a string although FM's career table binds it as a list of rows; the plugin expects the list and reports the history as unreadable otherwise. (Static.)

Row shapes (Static; which list carries which row type is **Inferred**):

- `careerstatsfull`: `SeasonYear`, `Team`, `Division`, `Nation`, `Name`, `Appearances`, `Goals`, `Assists`, `CleanSheets`, `Conceded`, `PlayerOfTheMatchAwards`, `Fee`.
- `staffHistory`: `Team`, `StartDate`, `EndDate`, `ContextJob`, `DateYearsRange`.
- `jobHistory`: `ManagerHistoryYear`, `ManagerHistoryTeam`, `ManagerHistoryLeague`, `ManagerHistoryPosition`, `ManagerHistoryTrophies`.

## Manager creation

- Screen order of a new career (Live, 2026-12-30): `GameCreationStartJourneyScreen`, `GameCreationAdvancedSetupScreen`, `GameCreationLoadDataBaseDialogScreen`, `GameCreationAdvancedSetupChooseTeamScreen`, `GameCreationManagerSelectionScreen`, `ManagerCreationScreen` (appearance), the persona screens, `AddManagerStartGamePanel`.
- The persona is a UI-side record, `FM.UI.ManagerPersonaReference` (a `DynamicReferenceWithNotify`), created by `FM.UI.ManagerPersonaModule.OpenManagerPersonaEditPanel`, held in its `m_managerPersonaReference` and bound in the persona screens as `manager`. Nothing reaches the native core until the summary screen's Next. (Static.)
- The persona wizard is three stepped screens. Details: 1 `ManagerPersonaNameStep`, 2 `ManagerPersonaNationStep`, 3 `ManagerPersonaFavouriteClubStep`. Background: football career, reputation, coaching badge. Management style: coaching, mental. Each step is instantiated by index; FM rebuilds it when the user navigates. (Static.)
- Persona properties (43): `FirstName`, `SecondName`, `MiddleName`, `PreferredFirstName`, `PreferredSecondName`, `Gender`, `DateOfBirth`, `CityOfBirth`, `NationOfBirth`, `SecondNationality`, `ThirdNationality`, `Language1`–`Language6`, `FavouriteClub`, `OtherFavouriteClub1`–`3`, `PastFootballCareer`, `PastNonFootballCareerJobArea`/`Type`/`Renown`, `CoachingQualificationBadgeID`, `Reputation`, and the coaching and mental attributes. (Static.)
- `DateOfBirth`, `Gender`, `CityOfBirth` and `NationOfBirth` are the same global properties on a person and on the persona. The persona screens bind the nationalities as `DbSummaryNation` references and read a `unid` pair from them when the manager is added; the city accepts a `CityReference`. (Static.)
- **The wizard tracks filled fields apart from the record.** Each step's Next button is enabled by panel counters (`NameMandatoryFieldsSelected` needs 3: first name, last name, pronouns; `NationMandatoryFieldsSelected` needs 3: nationality, city, first language), and only the controls' own events update them (`ManagerPersonaModule.OnCheckMandatoryField`, `OnCheckMandatoryRadioGroup`, `OnCheckMandatoryDropdown` through `UpdateMandatoryFields`). Writing the record with `InsertOrAssignWithNotify` shows a value but leaves Next disabled. (Static, disassembly.)
- So a field is filled by driving FM's own control (Static, disassembly):
  - Name boxes: `SI.Bindable.BindableTextEditBox.SetValue(string)` writes the bound field, shows the text and queues the box's text-changed events. The boxes are the elements named `Box` under `first-name-template` and `last-name-template`; `first-name-template` exists only in the Name step, so it also tells that the step is on screen.
  - Pronouns: `SI.Bindable.SIRadioGroup.SelectValue(index, notify: true, isInitialSelection: false, forceBinding: false)` under the element named `pronouns`. Index 0 is He/Him, 1 is She/Her; `manager.Gender` holds that int.
  - Date of birth: the `FM.UI.Widgets.DateSelectorWidget` named `DateSelectorWidget` holds its binding key (`m_bindingKey`) and binding subsystem (`m_bindings`); the value is an `FM.GamePlugin.GameDate` (`uint`: `year << 17 | dayOfYear << 8 | slot`). It is not a mandatory field.
- Nationalities are rows of `PossibleNationalities` (`DbSummaryNationReference`, kind 35, carrying a `unid` pair), languages `DbSummaryLanguageReference` (kind 34). City of birth is a `DbSummaryCityReference` (kind 30) before the game has started and a `CityReference` after. Which of the two branches a new career's manager creation runs in, and the full pair list of those references, are not established, so the plugin does not write them. (Static; open.)
- The summary screen's Next sends `EventStoreManagerProfile` (1903322219) with the persona record as data, to `SetupGame` before the game has started and to `game.GameAddManager` after. (Static.)
- Events (`FM.GamePlugin.InteropEventIDs`): `EventFmxAddManagerEditSession` 66 opens the native session; `EventFmxAddManager` 65 adds the manager, sent with the session as target and no data by `FM.UI.SessionHandlerModule` when the loading screen's continue button raises `NewGameCreatedEvent`, and by `AddManagerStartGamePanel`'s buttons; `EventFmxAbortAddManager` 67 aborts; `EventFmxCreateGame` 5; `EventFmxLoadGame` 8; `EventFmxLoadedSaveGame` 10; `EventFmxContinueGame` 13. These are the only managed senders of 65, 66 and 67 apart from a lobby handler. (Static, disassembly.)
- UI layers: `PanelManager` creates one element per layer under the document root, named after the layer; modal dialogs are children of the element named `ModalDialog`. (Static.)
- FM's classes for a modal: backdrop `sipopup-container`; card `notifications-modal-dialog-default-default`; title `heading-md`; body `body-md global-text-primary`; list rows `list-popup__item`; button row `notifications-modal-dialog-actions-default-type-confirm row-direction-normal`; buttons `buttons-button-secondary-default` / `buttons-button-primary-default` with a label `label-md global-text-primary`. All style by class, so they work on plain elements; only the primary button's gradient needs FM's `SIGradient` child. (Static, USS.)
- `ActionID.PersonRetire` is 1299075670. (Static.)

## Not yet confirmed in a running game

1. `game.Search` answering before a human manager exists, and whether it needs a minimum text length. No pre-career UI asset uses `game.search`; in a quick start the manager profile may be created before the database is loaded, and then there is nobody to search.
2. The value types of `DateOfBirth`, `Gender` and the history lists, and which history list a pure player or pure staff member answers.
3. How FM composes a manager's display `Name` from the persona's name fields, and what `Name`/`Surname` hold for a person with a common name.
4. What FM's nationality and city dropdowns store in the persona (reference class and pairs), so the plugin can fill them too.
5. The event order from the last persona screen to `GameCurrentManager` answering.

The plugin's interop trace (`TraceInterop` in the plugin's BepInEx configuration) records the events, the persona record and the values read, so one traced manager creation settles all five.

## How these facts were derived

1. Interop signatures: `ilspycmd -t <Type> BepInEx/interop/<Assembly>.dll`.
2. Property tables: the generated registration functions in `GameAssembly.dll` (`PropertyRegistration.Initialise` and each class's `GetPropertiesInternal`) run under an emulator; validated against live captures at 98 to 100 %.
3. UI bindings: UnityPy over `fm_Data/StreamingAssets/aa/StandaloneWindows64/ui-*.bundle`, reading each VisualTreeAsset's serialized binding paths and event contexts.
4. Record indexes: the `(index, uid, uid)` trailers of the people table in three career saves against `basic_people_db.dat`.
