# Architecture — FM Manager RP

> Authority: This document owns the intended shape of the system: its boundaries, the rules code must follow, and the reasons behind decisions. It also lists where the code does not match that intent yet. It does not restate what the repository already shows, such as file layout, configuration, or commands.

This document describes how **FM Manager RP** is meant to be put together and why. The product requirements live in [PRD.md](./PRD.md). The implementation sequence is divided into [Existing-Person Selection](features/existing-person-selection.md), [Existing-Person History](features/existing-person-history.md), and [Retire Original Person](features/retire-original-person.md).

Build Order steps 1–6 of Existing-Person Selection are implemented against FM27's interop surface as [GAME-INTERNALS.md](./GAME-INTERNALS.md) establishes it. They have not yet run in a live game; section 3 lists what that run must confirm. History transfer and retirement remain unbuilt, and the FM mechanisms their specs and this document assume for them do not exist (section 3).

---

## 1. System Shape

FM Manager RP is one in-process C# plugin for Windows Steam FM27. A testable core owns product decisions and operation state. A thin BepInEx/FM adapter owns UI hooks, interop references, native actions, threading, and game-version compatibility. There is no companion application, Rust backend, Python sidecar, or network service.

```text
Football Manager 27 process (Windows Steam)
┌──────────────────────────────────────────────────────────────┐
│ FM manager-creation UI                                       │
│        ▲ native controls, search, preview, validation         │
│        │                                                     │
│ BepInEx 6 IL2CPP plugin / FM adapter                         │
│  ┌────────────────────────────────────────────────────────┐  │
│  │ UI integration       Person data       FM lifecycle    │  │
│  │ ManagerPersona       interop/readers   native actions  │  │
│  └───────────────────────▲────────────────────────────────┘  │
│                          │ interfaces; main-thread boundary   │
│ Testable C# core         │                                   │
│  ┌───────────────────────┴────────────────────────────────┐  │
│  │ Eligibility and search                                │  │
│  │ Identity/history mapping                              │  │
│  │ Persona field planning                                │  │
│  │ Create → verify manager → retire → verify state machine│  │
│  └────────────────────────────────────────────────────────┘  │
│                          │                                   │
│ Local operation journal  │ pending operation and outcomes     │
│                          ▼                                   │
│             FM career state: new manager + retired original  │
└──────────────────────────────────────────────────────────────┘
```

### Core

The core has no reference to FM, BepInEx, Harmony, Unity, or Windows process APIs. It contains:

- Eligibility rules and search/query logic over plain person records.
- Immutable source-person, identity, history, and manager-persona models.
- Mapping from a selected source person to manager-creation changes.
- The lifecycle state machine and its observable outcomes.
- Validation that required identity/history is complete before the original can be retired.

### FM adapter

The adapter contains all game-specific integration:

- Manager-creation UI hooks and native controls.
- Person reads through FM's own search and property channels. The live career is the only person source.
- Manager-persona and history writes through the appropriate FM mechanisms.
- Main-thread dispatch for FM calls and native `PersonRetire` actions.
- Runtime resolution of interop members and build/layout compatibility checks.
- Readback of the new manager and original person to verify outcomes.

Inside the adapter, each folder owns one concern:

| Folder | Owns |
| --- | --- |
| `Interop/` | How FM is talked to, without naming FM: neutral values and references, the channel reader, the `IGameInterop` port, the interop trace. |
| `Fm/` | The only code that touches FM's types: members resolved by name, the calls made as FM's UI makes them, the hook host, FM's manager-creation controls. |
| `Selection/` | The FM names the feature reads (`SelectionContract`), the live readers over `IGameInterop`, the selector controller, and compatibility. |
| `UI/` | The selector view and the manager-creation host, built from FM's own controls and classes. |
| `Lifecycle/` | Turning FM's events and a confirmed selection into the core's operations, one at a time. |
| `Threading/` | The main-thread dispatcher and the background worker. |

Rule 11 holds the folders to this table.

Existing ValueScout, Sensible Shortlists, and FM27 editor code is research material. The plugin may port focused patterns with provenance, but it does not depend on those applications at runtime.

### Operation journal

A small atomic local journal records the pending operation before manager finalization: journal version, game build, original UID, new manager UID once known, where FM keeps each of the two records in the career (a hint for finding them again, never an identity), operation state, timestamps, and outcome/error. It does not contain a database dump or copied career history.

A verified successful operation clears its pending marker. An interrupted pending operation is reported on reload and is never retried against unmatched UIDs or identities. Local diagnostic records support the media-immersion investigation without becoming a second career database.

### Threading and external communication

FM's interop subsystem ticks once a frame on the game's main thread. The adapter's hook host runs all of the plugin's main-thread work from that tick: UI changes, FM calls, and the channel reader that reads FM's properties. A live read spans several ticks, so anything that reads FM runs on one background worker and waits there; it hands UI changes and FM calls back to the tick. The plugin never pumps FM's requests or replies itself and never waits on the main thread. The mod makes no network requests.

---

## 2. Rules

| Rule | Enforcement | Why it exists |
| --- | --- | --- |
| 1. The core never imports FM, BepInEx, Harmony, Unity, or process-memory APIs; only the adapter implements game-facing interfaces. | `DependencyArchitectureTests` (assembly and project-reference checks) | Game-independent behavior stays unit-testable, and FM updates do not fragment product rules. |
| 2. Structural lifecycle changes use FM's own actions and UI/edit mechanisms; direct structural memory or save-file writes are forbidden. | `ForbiddenApiTests` rejects process-write APIs and allows `unsafe` code only in the hook host, which reads the values FM hands it; `LiveManagerCreationPortTests` (fields are filled through FM's own controls); live action readback | Direct graph edits can race FM, skip side effects, and corrupt careers. |
| 3. Every FM interop, UI, and native-action call runs on FM's main thread: inside FM's own tick or callbacks, or through the adapter's main-thread dispatcher. Nothing waits there. | `MainThreadDispatcherTests`, `ChannelReaderTests`, `LiveManagerCreationPortTests`, and the live trace | Calling FM from a worker thread can crash the game or leave inconsistent state. A wait on that thread stops the tick that would answer it, so the game freezes until the wait times out. |
| 4. The original cannot be retired before the source is captured, the new manager UID is known, and required identity/history is verified. | `OperationStateMachineTests` | Premature retirement can destroy the source needed for the manager or leave no valid controlled identity. |
| 5. A creation is reported complete only after the manager and original outcomes are read back and match the requested operation. | `ExistingPersonIdentityCreationTests` for identity; `RetirementOperationTests` once retirement is built; live acceptance | Sending an action does not prove FM applied it. |
| 6. Unknown builds, missing members, invalid source data, and unmatched recovery state fail closed before mutation whenever sequencing allows it. | `CompatibilityGateTests`, `SelectionCompatibilityTests`, `InstalledGameInteropTests`, the live readers' tests, and unsupported-build manual check | Guessed payloads or identities can mutate the wrong person or career. |
| 7. The live career is the only person source; a person is used only after a live read whose unique id matches. | `PersonSearchServiceTests`, `PersonProfileReaderTests` (every person comes from a live read and its unique id is re-read before use) | A static base-database index ignores the player's actual database setup and cannot be resolved in a career, and a record index alone can name another person. |
| 8. The runtime is self-contained inside FM and makes no network requests; research tools are not runtime dependencies. | Solution dependency and network-usage checks | The MVP promises a native experience and local person-data privacy. |
| 9. Added UI uses FM-native controls, focus behavior, keyboard navigation, and scaling rather than a separate design system. | Keyboard-only journey and UI-scale inspection | Custom visual machinery would add inconsistency and unnecessary accessibility work. |
| 10. The operation journal is atomic, minimal, and never authoritative over FM's live state. | `OperationJournalTests`, `ExistingPersonIdentityCreationTests` | A stale or partial journal must not trigger retirement against the wrong career or person. |
| 11. Outside `Fm/`, adapter code names neither FM's assemblies nor reflection nor Harmony, and only the composition root names a class of `Fm/`; every other folder reaches FM through an interface `Fm/` implements. | `AdapterLayeringTests` | A member looked up outside `Fm/` is not resolved at start-up and not checked against the installed game, so it fails at the moment of use instead of failing closed (rule 6), and two lookups of one member can disagree. |
| 12. The core words every outcome and reason the user reads about a selection or an operation; the adapter adds only the labels of its own controls and why a call into FM failed. | The core's wording tests (`PersonSelectorSessionTests`, `ExistingPersonIdentityCreationTests` and `IdentityCreationOutcomesTests`); review for new adapter text. | Words chosen on both sides drift apart: an abandoned selection was once called a cancelled manager creation, and one half of a sentence pair was worded on each side. |

---

## 3. Where the Code Differs

- **History transfer and retirement are unbuilt, and cannot be built as this document describes them.** Rules 4 and 5 are enforced for identity only, and `RetirementOperationTests` does not exist. A static study of FM 27.2.1 ([GAME-INTERNALS.md](./GAME-INTERNALS.md), "Actions, retirement and history writes") found that FM's `PersonRetire` action retires the human manager and nobody else, that nothing retires another person on demand, and that a running career offers no way to write a person's history. The retirement half of the system shape, the adapter's "native `PersonRetire` actions", rule 4 and the decision "Separate manager followed by native retirement" therefore describe something FM does not support. They stay as written until the product decision on [existing-person-history.md](features/existing-person-history.md) and [retire-original-person.md](features/retire-original-person.md) is made; until then the plugin must never send `PersonRetire`.
- **The selection feature has not run in a live game.** Every FM member it uses resolves against the installed game (`InstalledGameInteropTests`), and its logic is tested against fakes of the two ports to FM. What only a running game can confirm is listed in [GAME-INTERNALS.md](./GAME-INTERNALS.md) under "Not yet confirmed"; the first of those, the game-level search answering before a manager exists, decides whether search works at all. The keyboard-only journey and UI-scale inspection of rule 9 are part of the same run.
- **Search needs the career's database loaded.** In the advanced-setup flow the database is loaded before manager creation. If a flow creates the manager profile before the database is loaded, the selector reports that the search is unavailable; it cannot offer people who are not loaded.
- **Pre-fill covers the names, the pronouns and the date of birth.** Nationality, second nationality and city of birth are shown in the preview and left to the user, because what FM's dropdowns store for them is not established. Football-career fields stay with normal manager creation by design.
- **People whose names cannot be split are not eligible.** FM exposes a display name and a surname, not first and second names. The first name is the display name without the surname at its end or its start; a single word, or a display name that does not contain the surname at either end, cannot fill the two mandatory name fields.
- **One operation at a time, across careers.** The journal is a single record. A verified identity that awaits history transfer blocks a new selection in another career until the journal file is removed, because nothing consumes it yet. What becomes of this depends on the same product decision.

---

## 4. Decisions and Trade-offs

- **Native BepInEx plugin instead of a companion application:** This gives the player the requested in-FM journey and reuses proven local integration patterns. It accepts patch-sensitive reverse engineering and Windows-only live testing. Revisit only if the manager-creation vertical slice proves that native UI or lifecycle integration cannot work.
- **Separate manager followed by native retirement:** FM creates its normal human-manager record, then the original is retired. This is more likely to preserve manager-specific state than reusing the original and is safer than direct deletion. It can leave immersion-breaking media appearances, which 0.1.0 explicitly accepts and records. Revisit after the core flow works and observed media cases justify a native removed-record or media-suppression feature.
- **Identity/history without full football-profile copying:** Normal manager-creation rules continue to control attributes and other football-profile decisions. This keeps the MVP focused and avoids a large mapping/validation surface. Revisit only through a new product requirement.
- **Selection creates only identity and the journal handoff:** Existing-Person Selection pre-populates supported identity fields, verifies the distinct manager identity, and leaves the original untouched. It hands an `IdentityVerified` journaled manager to Existing-Person History, which later hands a `HistoryVerified` operation to Retire Original Person. This keeps selection independently testable and prevents premature retirement; revisit only if a later lifecycle feature must merge the boundaries.
- **FM's own search is the person source:** The selector writes its text to the game-level search (`game.Search.Name`) and reads the people FM answers, as FM's global search card does. It is live, complete for the loaded career, and needs no index of our own. It depends on the search answering before a manager exists, which is inferred and not yet confirmed live. Ruled out: a manager's player search and shortlists, which need a manager; walking the people table by index, which costs one read per person; and an offline index of the base database, because careers re-index every person and renumber editor-data people, so a base record cannot be resolved in the career. Rule 7 used to allow offline readers as read-only supplements; that permission went with the offline resolver, because it described something that cannot be built. Revisit if the live run shows the search does not answer at that stage.
- **The unique id identifies a person; the record index only finds them:** FM addresses a person by a per-career index and identifies them by a unique id. The journal stores both; every use of a stored index re-reads the unique id and fails closed on a mismatch. The index is stable within a career, which is what recovery needs. Revisit if FM exposes a lookup by unique id.
- **The mod never commits manager creation:** FM's own start-game control sends the add-manager event. The mod fills fields, observes that event, and then reads the manager FM created. Sending the event itself would bypass FM's validation and could add a second manager. It offers the selection only while the first manager of a new single-player career is created: a network or fantasy-draft game, and a career that already has a manager, are refused before anything is read or written.
- **Fields are filled by driving FM's own controls:** FM's wizard tracks filled fields with counters that only its controls' events update, so the mod sets the name boxes and the pronoun group through their own methods, and the date through the binding FM's date control itself writes to, instead of writing the persona record. The controls stay FM's, so they remain editable and FM's validation is untouched. A field whose control contract is not established is left to the user and named in the status text. Revisit as the live trace establishes more controls.
- **Identity is verified on the created manager, by name and pronouns:** After FM adds the manager, the mod reads the career's human manager and compares the display name and surname with the names it derives from the original, and requires a different unique id. Where both are known, the pronouns must match too. Dates of birth and nationalities are not compared until the live trace shows their value formats. A user who edits the pre-filled names fails verification, as the spec requires. FM exposes no separate first and second name on a person, so the first name is the display name without the surname at its end or, for people FM shows surname first, at its start; a display name that has the surname at neither end is not split, because that would invent a first name. FM orders a manager's display name by its own rules, so the manager's may carry the two names in either order. Revisit when the live trace shows how FM composes a manager's display name. The original counts as unchanged when its identity is the same and no captured history row is missing; rows FM adds when the career starts are its own.
- **Fail-closed continuation of the minimal journal:** On load, Continue and start-up the mod reads the live manager before it decides anything. A pending operation with no manager is abandoned when it was left by an earlier run, and left alone when this run applied it, because its manager is still being created and the completion or the cancel decides it; with a manager that matches it is verified; with a manager that does not match it is abandoned, because that manager is not from this selection. The same holds when FM adds a manager while an operation from an earlier run is still pending: only an operation applied in this run can fail verification. FM's abort of manager creation ends that claim: an operation whose creation was aborted is afterwards treated like one an earlier run left. A verified operation is left untouched whenever the loaded career's manager is not provably its own: another unique id, or the same id under other names, because the first managers of two careers on one database can share an id and FM does not rename a manager. An unreadable state always leaves the journal as it was and is asked again: a completion retries for thirty seconds before it says that the manager could not be checked yet. A new selection replaces a failed, abandoned or never-finished one, and never a verified one.
- **A minimal local operation journal:** The journal makes a crash between creation and retirement visible and recoverable without storing a second career database. It holds identifiers, record hints, the game build, the state and timestamps. Revisit only if FM itself provides a durable equivalent transaction.
- **Reads are driven by FM's tick and awaited on a worker:** A read registers a node, opens a channel and takes the last value after the channel goes quiet, because FM answers more than once and its first answer can be null. The pattern and timing are ported from ValueScout and Sensible Shortlists. Ruled out: pumping FM's requests and replies from the plugin, which froze the game for each read and reached FM's interop layer from inside its own callback. Rule 3 therefore asks for FM's main thread and not for the dispatcher: the hook host's tick is already on that thread, and only work handed over by the worker crosses the dispatcher.
- **Runtime compatibility probing and fail-closed compatibility:** Reflection-based resolution allows builds without proprietary FM assemblies and reduces patch fragility. It sacrifices compile-time checking, so `InstalledGameInteropTests` resolves every member against an installed game without starting it, and at run time the feature is enabled only for a known game build whose reference classes declare every property the contract names. Revisit if a game update changes a member in a way the probe does not see.
- **Only `Fm/` touches FM (rule 11):** The first live bridge spread reflection over FM across the bridge, the UI host and the compatibility probe, and each copy guessed differently. The rule was added when the architecture check found the layering test enforcing something the rules did not state.
- **The core words outcomes (rule 12):** Added when the architecture check found user-facing wording on both sides of the core boundary; the adapter's three wording functions moved into the core.
- **An opt-in interop trace:** With `TraceInterop` on, the plugin writes what it asked FM and what FM answered to a local file, shortened so a list shows its size and first items. It exists to settle the facts only a running game can confirm, is off by default, and is never sent anywhere. While it is on, each read of a person is followed by a read of the properties named as trace probes in the selection contract, whose answers go to the trace and nowhere else.
- **Native FM UI instead of a custom design system (rule 9):** The selector is built from FM's own control types and USS classes inside FM's modal layer, and the entry action sits in the wizard's name step. An outcome that arrives after the name step is gone is shown as a notice in the same modal layer. `DESIGN.md` remains a template until custom visual design is actually needed.
- **Research reuse without runtime coupling:** ValueScout, Sensible Shortlists and the editor work provide proven formats and techniques, but this project remains a focused mod. Shared libraries are introduced only when two real implementations need the same stable contract.
