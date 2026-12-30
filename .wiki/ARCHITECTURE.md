# Architecture — FM Manager RP

> Authority: This document owns the intended shape of the system: its boundaries, the rules code must follow, and the reasons behind decisions. It also lists where the code does not match that intent yet. It does not restate what the repository already shows, such as file layout, configuration, or commands.

This document describes how **FM Manager RP** is meant to be put together and why. The product requirements live in [PRD.md](./PRD.md). The implementation sequence is divided into [Existing-Person Selection](features/existing-person-selection.md), [Existing-Person History](features/existing-person-history.md), and [Retire Original Person](features/retire-original-person.md).

Build Order steps 1–6 of Existing-Person Selection establish the .NET 6 toolchain, the core/adapter split, the enforcement tests for these rules, the versioned selection contracts, the native selector boundary, and the synthetic identity-creation/continuation flow; history transfer and retirement remain unbuilt.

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
| 1. The core never imports FM, BepInEx, Harmony, Unity, or process-memory APIs; only the adapter implements game-facing interfaces. | `DependencyArchitectureTests` (assembly and project-reference checks) | Game-independent behavior stays unit-testable, and FM updates do not fragment product rules. |
| 2. Structural lifecycle changes use FM's own actions and UI/edit mechanisms; direct structural memory or save-file writes are forbidden. | `ForbiddenApiTests` rejects process-write APIs; live action readback | Direct graph edits can race FM, skip side effects, and corrupt careers. |
| 3. Every FM interop, UI, and native-action call crosses the adapter's main-thread dispatcher. | Dispatcher unit tests and live trace | Calling FM from a worker thread can crash the game or leave inconsistent state. |
| 4. The original cannot be retired before the source is captured, the new manager UID is known, and required identity/history is verified. | `OperationStateMachineTests` | Premature retirement can destroy the source needed for the manager or leave no valid controlled identity. |
| 5. A creation is reported complete only after the manager and original outcomes are read back and match the requested operation. | `RetirementOperationTests` and live acceptance | Sending an action does not prove FM applied it. |
| 6. Unknown builds, missing members, invalid source data, and unmatched recovery state fail closed before mutation whenever sequencing allows it. | `CompatibilityGateTests`, `SelectionCompatibilityTests`, `SelectionContractCatalogTests`, reader/malformed-fixture tests, and unsupported-build manual check | Guessed payloads or identities can mutate the wrong person or career. |
| 7. The live new-career person source is authoritative; offline readers are read-only supplements and cannot select a UID absent from that source. | Adapter contract tests | A static base-database index can ignore the player's actual database setup. |
| 8. The runtime is self-contained inside FM and makes no network requests; research tools are not runtime dependencies. | Solution dependency and network-usage checks | The MVP promises a native experience and local person-data privacy. |
| 9. Added UI uses FM-native controls, focus behavior, keyboard navigation, and scaling rather than a separate design system. | Keyboard-only journey and UI-scale inspection | Custom visual machinery would add inconsistency and unnecessary accessibility work. |
| 10. The operation journal is atomic, minimal, and never authoritative over FM's live state. | Journal interruption/corruption tests | A stale or partial journal must not trigger retirement against the wrong career or person. |

---

## 3. Where the Code Differs

- **Identity selection exists over synthetic contracts; history and retirement remain unbuilt:** Steps 1–6 of Existing-Person Selection provide the .NET 6 scaffold, game-independent core models and rules, BepInEx adapter shell, main-thread dispatcher, compatibility gate, live-source resolver, operation state machine, atomic journal, eligibility/search/preview/selector session, and the adapter selector boundary. Core owns the identity-creation operation orchestration and its observable outcomes in `FmManagerRp.Core.Creation.ExistingPersonIdentityCreation`, using core ports for live person/profile reads, persona writes and commit, manager readback, and main-thread dispatch. The adapter implements those ports over `ISelectionInterop` and `IMainThreadDispatcher` while keeping readers, writers, contracts, layouts, views, and interop in the adapter; its manager-creation reader exposes only persona and created-manager-UID reads, leaving positive and distinct manager-UID validation in core; it rejects malformed confirmed selections with a missing or non-positive identity before live reads, revalidates a confirmed selection, journals the original as `IdentityPending` before writing, pre-populates only the captured manager-persona name fields, commits manager creation through the main-thread writer, reads back the distinct manager UID and persona, verifies the unchanged original from the same single live read, persists `IdentityVerified` or `IdentityVerificationFailed` for proven mismatches, changed originals, or equal/invalid manager UIDs with identity-failure copy stating the original state and that the operation is not ready for history transfer, leaves a pending journal untouched when original or persona readback is unreadable, abandons pending work on FM validation failure, gates cancellation and completion on compatibility before reading live state, confirms live manager absence before committing on completion and before abandoning on cancellation or exit before creation (verifying instead when a manager exists and keeping the journal when the UID is unreadable or invalid), and resumes matched journals on reload/Continue while revalidating compatibility, leaving pending and verified journals untouched when live readback is unreadable and invalidating verified state only on a proven mismatch, and treats the original as unconfirmed in a fresh service until live verification matches, reporting it as unconfirmed on mismatch or invalidation paths. History transfer and retirement are still unbuilt; close these gaps through the Build Orders in [existing-person-history.md](features/existing-person-history.md) and [retire-original-person.md](features/retire-original-person.md), not by copying ValueScout's application architecture wholesale.
- **Selection contracts are versioned but not yet live-verified:** Steps 2–6 of Existing-Person Selection use a versioned selection contract, readers for person search, identity/history, manager persona, and manager UID readback, plus sanitized synthetic fixtures. Its build string, record kinds, and reference identifiers come from the installed FM 27.2.1.2536568 interop metadata and prior research, not from a recorded disposable-play capture. Synthetic eligibility trait members (`IsGenerated`, `IsNewgen`, `IsHumanManaged`, `IsRetired`) and manager persona members await live capture. Selection writes only the contract's captured `FirstName` and `SecondName` persona members, and manager identity verification compares those captured names plus the distinct manager UID; manager common-name and career persona fields are not in the captured persona contract and remain unverified, not guessed. Required interop members include the person playing- and non-playing-history members used by profile reads. Compatibility checks go through an injected runtime probe; the production runtime has no live probe yet and fails closed as unsupported, and both selector opening and identity-creation operations gate on compatibility before reading live source. Unknown builds, members, value layouts, and unavailable live runtime probes fail closed.
- **Live identity creation and continuation remain unverified:** The complete identity flow — apply, commit, identity readback, cancellation, interruption abandonment, recovery of a commit interrupted before journal update, and save/reload/Continue resume — is exercised over sanitized synthetic fixtures. Live disposable-install confirmation, real FM manager creation and persona readback, FM save/reload, and live reload recovery remain unconfirmed and must be checked on a disposable installation.
- **Native selector binding and live accessibility check are unverified:** Steps 4–6 add the manager-creation entry action, live-source catalog loading, eligible search, preview states, keyboard command mapping behind `IExistingPersonSelectorView`, persona application, and completion/continuation behind the interop boundary while leaving control editability and FM validation to the native controls. No Harmony/FM-native control binding exists yet, so neither the selector nor its pre-population and completion hooks are yet reachable from FM's manager-creation screen, and FM-native focus, keyboard-only, UI-scale, editable-control, and validation behavior have not been inspected live. Live binding must render snapshots on FM-native controls and re-run the keyboard-only and UI-scale checks; `DESIGN.md` remains unchanged.
- **Retirement operation tests are absent:** Rule 5's `RetirementOperationTests` belong to [Retire Original Person](features/retire-original-person.md) and do not exist yet. Until retirement is built, rule 5 is enforced for identity creation by the identity verification and readback tests and needs live acceptance when retirement is implemented.
- **Native contracts are unverified:** Exact manager-creation, detailed-history, and retirement payloads require live capture. The adapter must not expose guessed contracts as supported behavior.
- **Detailed non-playing history is not yet implemented:** Existing research identifies playing history more completely than non-playing history. The source adapter and mapping tests must close this gap before FR-011 can be accepted.

---

## 4. Decisions and Trade-offs

- **Native BepInEx plugin instead of a companion application:** This gives the player the requested in-FM journey and reuses proven local integration patterns. It accepts patch-sensitive reverse engineering and Windows-only live testing. Revisit only if the manager-creation vertical slice proves that native UI or lifecycle integration cannot work.
- **Separate manager followed by native retirement:** FM creates its normal human-manager record, then the original is retired. This is more likely to preserve manager-specific state than reusing the original and is safer than direct deletion. It can leave immersion-breaking media appearances, which 0.1.0 explicitly accepts and records. Revisit after the core flow works and observed media cases justify a native removed-record or media-suppression feature.
- **Identity/history without full football-profile copying:** Normal manager-creation rules continue to control attributes and other football-profile decisions. This keeps the MVP focused and avoids a large mapping/validation surface. Revisit only through a new product requirement.
- **Selection creates only identity and the journal handoff:** Existing-Person Selection pre-populates supported identity/career fields, verifies the distinct manager identity, and leaves the original untouched. It hands an `IdentityVerified` journaled manager to Existing-Person History, which later hands a `HistoryVerified` operation to Retire Original Person. This keeps selection independently testable and prevents premature retirement; revisit only if a later lifecycle feature must merge the boundaries.
- **Manager identity verification uses captured persona fields:** The captured manager-persona contract exposes UID, first name, and second name, so verification compares the selected person's captured names and distinct manager UID. Manager common-name and career fields stay outside verified support until live capture adds them; revisit when that contract is captured rather than guessing members.
- **Fail-closed continuation of the minimal journal:** On load/Continue, a pending journal with a confirmed absent created manager is abandoned and cleared, while a pending journal with a created manager is verified from live readback without retrying commit, and completion re-checks the live manager before committing so retrying it verifies an existing manager instead of creating another; an unreadable or invalid manager UID keeps the pending journal and reports failure, and verified or failed journals are revalidated with a live readback; pending verification persists `IdentityVerificationFailed` only for a proven mismatch, changed original, or equal/invalid manager UID, only a proven live mismatch invalidates a verified identity, and a transient unreadable original or persona readback leaves either journal untouched and reports failure. This keeps the journal minimal and never treats stale state as success.
- **Live new-career data over an offline person index:** Native data reflects the actual career setup and avoids stale UID mappings. Read-only parsers can supplement missing fields but cannot independently authorize selection. Revisit if manager-creation person search proves unavailable and a spec accepts a narrower database compatibility contract.
- **A minimal local operation journal:** The journal makes a crash between creation and retirement visible and recoverable without storing a second career database. It adds a small persistence boundary. Revisit only if FM itself provides a durable equivalent transaction.
- **Runtime compatibility probing and fail-closed compatibility:** Reflection-based resolution allows builds without proprietary FM assemblies and reduces patch fragility. It sacrifices compile-time checking for those members, so adapter fixtures and live acceptance are mandatory. Compatibility is evaluated through an injected runtime probe reporting the running build and resolved interop members; with no live probe available the feature reports the operation unsupported and fails closed, and both selector opening and identity-creation operations gate on the result. Revisit the fail-closed default when the runtime probe is implemented against live FM interop.
- **Native FM UI instead of a custom design system (rule 9):** The selector uses FM's native manager-creation controls so it feels like manager creation and inherits FM's interaction conventions. `DESIGN.md` remains a template until custom visual design is actually needed.
- **Research reuse without runtime coupling:** ValueScout and the editor work provide proven formats and spike techniques, but this project remains a focused mod rather than another ValueScout client feature. Shared libraries are introduced only when two real implementations need the same stable contract.
