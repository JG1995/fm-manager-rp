# Architecture — FM Manager RP

> Authority: This document owns the intended shape of the system: its boundaries, the rules code must follow, and the reasons behind decisions. It also lists where the code does not match that intent yet. It does not restate what the repository already shows, such as file layout, configuration, or commands.

This document describes how **FM Manager RP** is meant to be put together and why. The product requirements live in [PRD.md](./PRD.md). The implementation sequence is divided into [Existing-Person Selection](features/existing-person-selection.md), [Existing-Person History](features/existing-person-history.md), and [Retire Original Person](features/retire-original-person.md).

The first feature Build Order step establishes the .NET 6 toolchain, the core/adapter split, and the enforcement tests for these rules; the product features remain unbuilt.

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
- Person-source readers. FM interop and the live new-career state are authoritative; a read-only local parser may supply fields unavailable through interop only when the selected UID still resolves in the current new-career source.
- Manager-persona and history writes through the appropriate FM mechanisms.
- Main-thread dispatch for FM calls and native `PersonRetire` actions.
- Runtime resolution of interop members and build/layout compatibility checks.
- Readback of the new manager and original person to verify outcomes.

Existing ValueScout, Sensible Shortlists, and FM27 editor code is research material. The plugin may port focused patterns with provenance, but it does not depend on those applications at runtime.

### Operation journal

A small atomic local journal records the pending operation before manager finalization: journal version, game build, original UID, new manager UID once known, operation state, timestamps, and outcome/error. It does not contain a database dump or copied career history.

A verified successful operation clears its pending marker. An interrupted pending operation is reported on reload and is never retried against unmatched UIDs or identities. Local diagnostic records support the media-immersion investigation without becoming a second career database.

### Threading and external communication

FM interop, UI, and native-action calls run on FM's required main thread. CPU-only eligibility, mapping, and search work may run elsewhere, but adapter calls are marshalled back to that boundary. The mod makes no network requests.

---

## 2. Rules

| Rule | Enforcement | Why it exists |
| --- | --- | --- |
| 1. The core never imports FM, BepInEx, Harmony, Unity, or process-memory APIs; only the adapter implements game-facing interfaces. | `ArchitectureTests` plus project-reference checks | Game-independent behavior stays unit-testable, and FM updates do not fragment product rules. |
| 2. Structural lifecycle changes use FM's own actions and UI/edit mechanisms; direct structural memory or save-file writes are forbidden. | `ArchitectureTests` rejects process-write APIs; live action readback | Direct graph edits can race FM, skip side effects, and corrupt careers. |
| 3. Every FM interop, UI, and native-action call crosses the adapter's main-thread dispatcher. | Dispatcher unit tests and live trace | Calling FM from a worker thread can crash the game or leave inconsistent state. |
| 4. The original cannot be retired before the source is captured, the new manager UID is known, and required identity/history is verified. | `OperationStateMachineTests` | Premature retirement can destroy the source needed for the manager or leave no valid controlled identity. |
| 5. A creation is reported complete only after the manager and original outcomes are read back and match the requested operation. | `RetirementOperationTests` and live acceptance | Sending an action does not prove FM applied it. |
| 6. Unknown builds, missing members, invalid source data, and unmatched recovery state fail closed before mutation whenever sequencing allows it. | `CompatibilityTests`, malformed-fixture tests, and unsupported-build manual check | Guessed payloads or identities can mutate the wrong person or career. |
| 7. The live new-career person source is authoritative; offline readers are read-only supplements and cannot select a UID absent from that source. | Adapter contract tests | A static base-database index can ignore the player's actual database setup. |
| 8. The runtime is self-contained inside FM and makes no network requests; research tools are not runtime dependencies. | Solution dependency and network-usage checks | The MVP promises a native experience and local person-data privacy. |
| 9. Added UI uses FM-native controls, focus behavior, keyboard navigation, and scaling rather than a separate design system. | Keyboard-only journey and UI-scale inspection | Custom visual machinery would add inconsistency and unnecessary accessibility work. |
| 10. The operation journal is atomic, minimal, and never authoritative over FM's live state. | Journal interruption/corruption tests | A stale or partial journal must not trigger retirement against the wrong career or person. |

---

## 3. Where the Code Differs

- **Feature behavior remains unbuilt:** The step-1 scaffold provides the .NET 6 solution, game-independent core models and rules, BepInEx adapter shell, main-thread dispatcher, compatibility gate, live-source resolver, operation state machine, and atomic journal. Step 4 of Existing-Person Selection adds game-independent eligibility, search, preview, and selector-session state plus an adapter entry action, controller, and native-view boundary. Step 5 adds game-independent persona mapping and an adapter `ExistingPersonSelectionApplier` that revalidates the confirmed selection, journals the original as `IdentityPending` before writing, and pre-populates only the captured manager-persona name fields without locking controls or committing creation. Manager finalization and identity readback/verification, history transfer, and retirement are still unbuilt; close these gaps through the Build Orders in [existing-person-selection.md](features/existing-person-selection.md), [existing-person-history.md](features/existing-person-history.md), and [retire-original-person.md](features/retire-original-person.md), not by copying ValueScout's application architecture wholesale.
- **Selection contracts are versioned but not yet live-verified:** Step 2 of Existing-Person Selection adds a versioned selection contract, readers for person search, identity/history reading, manager persona, and manager UID readback, plus sanitized synthetic fixtures. Its build string, record kinds, and reference identifiers come from the installed FM 27.2.1.2536568 interop metadata and prior research, not from a recorded disposable-play capture. Step 4 adds synthetic eligibility trait members (`IsGenerated`, `IsNewgen`, `IsHumanManaged`, `IsRetired`) and fixtures so generated, newgen, human-managed, retired, and unreadable people can be evaluated; these member names and value types also await live capture. Exact live binding names and behavior must be confirmed in the later Build Order steps and corrected in the contract before they are treated as supported. Selection application writes only the contract's captured `FirstName` and `SecondName` persona members; additional manager-creation career fields await live capture and are not guessed. Unknown builds, members, and value layouts fail closed.
- **Identity slice proof is synthetic:** Step 3 of Existing-Person Selection adds a hard-coded identity-creation slice, journaling, cancellation, and reload verification over the selection interop, exercised with sanitized fixtures. Live disposable-install confirmation, FM save/reload, and manager common-name readback remain unconfirmed; the proof fails closed when a selected common name cannot be read back from the manager persona contract.
- **Native selector binding and live accessibility check are unverified:** Step 4 adds the manager-creation entry action, live-source catalog loading, eligible search, preview states, and keyboard command mapping behind `IExistingPersonSelectorView`, and step 5 applies a confirmed selection through the manager-persona writer boundary while leaving control editability and FM validation to the native controls. No Harmony/FM-native control binding exists yet, so neither the selector nor its pre-population is yet reachable from FM's manager-creation screen, and FM-native focus, keyboard-only, UI-scale, editable-control, and validation behavior have not been inspected live. Live binding must render snapshots on FM-native controls and re-run the keyboard-only and UI-scale checks; `DESIGN.md` remains unchanged.
- **Native contracts are unverified:** Exact manager-creation, detailed-history, and retirement payloads require live capture. The adapter must not expose guessed contracts as supported behavior.
- **Detailed non-playing history is not yet implemented:** Existing research identifies playing history more completely than non-playing history. The source adapter and mapping tests must close this gap before FR-011 can be accepted.

---

## 4. Decisions and Trade-offs

- **Native BepInEx plugin instead of a companion application:** This gives the player the requested in-FM journey and reuses proven local integration patterns. It accepts patch-sensitive reverse engineering and Windows-only live testing. Revisit only if the manager-creation vertical slice proves that native UI or lifecycle integration cannot work.
- **Separate manager followed by native retirement:** FM creates its normal human-manager record, then the original is retired. This is more likely to preserve manager-specific state than reusing the original and is safer than direct deletion. It can leave immersion-breaking media appearances, which 0.1.0 explicitly accepts and records. Revisit after the core flow works and observed media cases justify a native removed-record or media-suppression feature.
- **Identity/history without full football-profile copying:** Normal manager-creation rules continue to control attributes and other football-profile decisions. This keeps the MVP focused and avoids a large mapping/validation surface. Revisit only through a new product requirement.
- **Selection creates only identity and the journal handoff:** Existing-Person Selection pre-populates supported identity/career fields, verifies the distinct manager identity, and leaves the original untouched. It hands an `IdentityVerified` journaled manager to Existing-Person History, which later hands a `HistoryVerified` operation to Retire Original Person. This keeps selection independently testable and prevents premature retirement; revisit only if a later lifecycle feature must merge the boundaries.
- **Live new-career data over an offline person index:** Native data reflects the actual career setup and avoids stale UID mappings. Read-only parsers can supplement missing fields but cannot independently authorize selection. Revisit if manager-creation person search proves unavailable and a spec accepts a narrower database compatibility contract.
- **A minimal local operation journal:** The journal makes a crash between creation and retirement visible and recoverable without storing a second career database. It adds a small persistence boundary. Revisit only if FM itself provides a durable equivalent transaction.
- **Runtime member resolution and fail-closed compatibility:** Reflection-based resolution allows builds without proprietary FM assemblies and reduces patch fragility. It sacrifices compile-time checking for those members, so adapter fixtures and live acceptance are mandatory.
- **Native FM UI instead of a custom design system (rule 9):** The selector uses FM's native manager-creation controls so it feels like manager creation and inherits FM's interaction conventions. `DESIGN.md` remains a template until custom visual design is actually needed.
- **Research reuse without runtime coupling:** ValueScout and the editor work provide proven formats and spike techniques, but this project remains a focused mod rather than another ValueScout client feature. Shared libraries are introduced only when two real implementations need the same stable contract.
