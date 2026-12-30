# Product Requirements Document: FM Manager RP

> Authority: This document owns product-level requirements — goals, success metrics, user journeys, functional and non-functional requirements, and release criteria. It does not own product purpose or scope boundaries, feature-level design, the delivery schedule, or current architecture.

This document translates the vision in [CONCEPT.md](./CONCEPT.md) into testable requirements for **FM Manager RP 0.1.0**. It describes what the native new-career MVP must do and how we will know it is ready to ship.

For detailed requirements and the Build Orders, see [Existing-Person Selection](features/existing-person-selection.md), [Existing-Person History](features/existing-person-history.md), and [Retire Original Person](features/retire-original-person.md). For when work is scheduled, see [TODO.md](./TODO.md).

---

## 1. Overview

**Release target:** `0.1.0 — native new-career MVP`

**Status:** Accepted

This release lets a single-player FM27 user start a new career as an existing real person. It delivers the native selection, identity/history transfer, and native retirement pillars from [CONCEPT.md](./CONCEPT.md). Media suppression, hard deletion, existing-save support, generated people, and full football-profile transfer are deliberately deferred.

---

## 2. Goals and Non-Goals

### 2.1 Goals

1. **Native selection:** The player can select an eligible real person from within FM's new-career manager-creation flow.
2. **Continuity:** The new human manager receives the selected person's identity and complete playing/non-playing history while ordinary manager-attribute rules remain intact.
3. **One active incarnation:** After the career exists, FM retires the original person so they no longer occupy an active playing or staff role.
4. **Durable, safe behavior:** Identity, history, and retirement persist through normal save/load/continue flows, and unsupported or failed operations fail visibly without direct structural edits.

### 2.2 Non-Goals

- Eliminating every media reference to the retired original in this release; observed cases are documented for later immersion work.
- Physically deleting the original, reusing its record as the human manager, or renaming it for immersion.
- Supporting existing saves, generated people, multiplayer, or wholesale football-profile copying.

---

## 3. Success Metrics

No telemetry is collected. Acceptance uses automated mapping tests and a documented manual FM test matrix on Windows.

| Metric | Goal | Baseline | Target | Measurement method |
| --- | --- | --- | --- | --- |
| End-to-end career creation | 1, 3 | No mod exists | Every required case in the eligibility matrix completes the native journey | Manual FM run for an active player, active staff member, and another eligible real person |
| Identity/history fidelity | 2 | No transferred data | Every required identity field and every source history row matches the selected person | Fixture-based mapping tests plus comparison with the resulting FM manager profile |
| Original deactivation | 3 | Original remains active by default | Every accepted test case leaves the original retired and outside active playing/staff roles | FM profile, squad/staff, and retirement checks after career creation |
| Persistence | 4 | Unverified | All checked fields and lifecycle states remain correct after one save/reload and one Continue | Manual acceptance run for each required test case |
| Unsupported-operation safety | 4 | Unverified | Every simulated missing-member, unsupported-build, and failed-action case reports failure and performs no direct structural write | Automated adapter tests plus unsupported-build manual check |
| Immersion-issue visibility | 3 | Unknown | Every media appearance by the retired original observed during acceptance is recorded with reproduction steps | Acceptance-run notes; no zero-occurrence target for 0.1.0 |

---

## 4. Users and Use Cases

The user segments are defined in [CONCEPT.md](./CONCEPT.md). These use cases cover their common new-career workflow.

| ID | Segment | Use case | Priority |
| --- | --- | --- | --- |
| UC-01 | Role-playing FM player | As a player, I want to select an existing real person during manager creation so that I can begin a career as them. | Must |
| UC-02 | Role-playing FM player | As a player, I want to review the person's identity and history before confirming so that I know I selected the right person. | Must |
| UC-03 | What-if scenario player | As a player, I want the original retired after my manager is created so that there are not two active versions of us. | Must |
| UC-04 | Any supported user | As a player, I want unsupported or failed operations reported clearly so that I do not mistake a partial or unsafe result for success. | Must |

---

## 5. User Journeys

### 5.1 Become an existing person

**Covers:** UC-01, UC-02, UC-03, UC-04

1. The player starts a new single-player career and enters manager creation.
2. The player opens the existing-person selector.
3. The player searches the real people available to the new career and selects a result.
4. The mod shows the selected person's identity and playing/non-playing history for confirmation.
5. After confirmation, the mod pre-populates the supported manager-creation fields without locking FM's normal controls.
6. The player reviews or adjusts ordinary manager choices and completes creation.
7. FM creates a career with a separate human-manager record carrying the selected identity and history.
8. The mod sends FM's native retirement action for the original after the career exists.
9. The player controls the new manager, and the original no longer occupies an active playing or staff role.

**Failure paths:** An empty search shows an empty state. An ineligible person or incomplete source data is rejected before changes. An unsupported build or missing interop member disables the operation before career finalization. If retirement fails unexpectedly after the career was created, FM remains usable and the mod reports that the original may still be active; it does not claim success or attempt direct deletion.

### 5.2 Verify persistence

**Covers:** UC-01, UC-03, UC-04

1. The player saves the new career after successful creation and retirement.
2. The player reloads the save.
3. The manager's identity and history and the original's retired state remain correct.
4. The player advances with Continue and confirms that the state still holds and FM remains stable.

**Failure paths:** If a game update makes required interop behavior incompatible, the mod disables its operations and reports the compatibility problem instead of applying guessed changes.

---

## 6. Functional Requirements

Each requirement links to the feature specification or specifications that deliver it.

### 6.1 Existing-person selection

| ID | Requirement | Priority | Use case | Feature spec |
| --- | --- | --- | --- | --- |
| FR-001 | The system shall provide an existing-person selection action within new-career manager creation. | Must | UC-01 | [existing-person-selection](features/existing-person-selection.md) |
| FR-002 | The system shall search people available to the career being created and limit eligible results to real, non-generated people with the required readable data. | Must | UC-01 | [existing-person-selection](features/existing-person-selection.md) |
| FR-003 | The system shall show the selected person's identity and playing/non-playing history before the selection is applied. | Must | UC-02 | [existing-person-selection](features/existing-person-selection.md) |
| FR-004 | The system shall leave ordinary manager-creation controls editable after applying a selection. | Must | UC-01 | [existing-person-selection](features/existing-person-selection.md) |

### 6.2 Manager identity and history

| ID | Requirement | Priority | Use case | Feature spec |
| --- | --- | --- | --- | --- |
| FR-010 | The system shall pre-populate supported manager-creation fields with the selected person's identity and relevant career information. | Must | UC-01 | [existing-person-selection](features/existing-person-selection.md) |
| FR-011 | The system shall create a separate human-manager record with the selected identity while leaving attributes and other football-profile decisions to normal manager-creation rules. | Must | UC-01 | [existing-person-selection](features/existing-person-selection.md) |
| FR-012 | The system shall transfer the selected person's complete playing and non-playing history to the new human manager and verify its fidelity before the original can be retired. | Must | UC-01 | [existing-person-history](features/existing-person-history.md) |

### 6.3 Original-person lifecycle

| ID | Requirement | Priority | Use case | Feature spec |
| --- | --- | --- | --- | --- |
| FR-020 | After the new career and human manager exist, the system shall retire the original through FM's native retirement action. | Must | UC-03 | [retire-original-person](features/retire-original-person.md) |
| FR-021 | The system shall not send a second retirement action for an original that is already retired. | Must | UC-03 | [retire-original-person](features/retire-original-person.md) |
| FR-022 | The system shall verify the retirement outcome and shall not report successful completion when the original remains active or the outcome is unknown. | Must | UC-03, UC-04 | [retire-original-person](features/retire-original-person.md) |

### 6.4 Compatibility and persistence

| ID | Requirement | Priority | Use case | Feature spec |
| --- | --- | --- | --- | --- |
| FR-030 | The system shall preserve the manager's transferred identity/history and the original's retired state through save, reload, and Continue. | Must | UC-01, UC-03 | [selection](features/existing-person-selection.md), [history](features/existing-person-history.md), [retirement](features/retire-original-person.md) |
| FR-031 | The system shall disable operations and report an explicit error when the game build, required data, or required interop behavior is unsupported. | Must | UC-04 | [selection](features/existing-person-selection.md), [history](features/existing-person-history.md), [retirement](features/retire-original-person.md) |
| FR-032 | The system shall record observed post-retirement media appearances by the original for later immersion work without treating them as a failed MVP creation. | Must | UC-03 | [retire-original-person](features/retire-original-person.md) |

---

## 7. Non-Functional Requirements

| ID | Category | Requirement | Verification |
| --- | --- | --- | --- |
| NFR-01 | Performance | A text search against the supported new-career person source shall return a usable result set within 2 seconds on the documented Windows reference machine. | Timed manual search plus automated core-query timing |
| NFR-02 | Reliability | Structural lifecycle changes shall use FM's own actions on its required thread; the mod shall not directly rewrite person graphs, save structures, squads, or contracts. | Architecture test/review and live action readback |
| NFR-03 | Recovery | A failed or unconfirmed action shall produce an observable error state and shall never be presented as a completed creation. | Automated failure-path tests and manual failed-action run |
| NFR-04 | Privacy | The mod shall operate locally and shall not send person, save, or career data to a network service. | Dependency/network review |
| NFR-05 | Accessibility | Added controls shall follow FM's native focus, keyboard, scaling, and control conventions. | Keyboard-only journey and UI inspection at supported UI scales |
| NFR-06 | Compatibility | The initial target is Windows Steam FM27 with BepInEx 6 IL2CPP and .NET 6; accepted game builds shall be recorded, and unknown builds shall fail closed. | Automated build/member-resolution tests and Windows acceptance run |
| NFR-07 | Localisation | Added UI copy shall be English for 0.1.0; person names, clubs, and history data shall use FM's supplied text without lossy conversion. | Unicode fixture tests and manual profile comparison |

---

## 8. Constraints and Dependencies

### 8.1 Constraints

- **Undocumented FM internals:** Manager creation, person search, and lifecycle behavior depend on reverse-engineered interop contracts that can change with game updates.
- **Windows acceptance environment:** Unit tests can run without FM, but final interop and lifecycle verification requires Windows Steam FM27.
- **New-career ordering:** The original must remain available for reading until the new manager has been created; retirement occurs only after the career exists.
- **No bundled proprietary assemblies:** FM and BepInEx interop assemblies remain machine-local and are resolved on the target installation.

### 8.2 Dependencies

| Dependency | Used for | Risk if unavailable | Mitigation |
| --- | --- | --- | --- |
| Windows Steam FM27 | FR-001–FR-032 | The feature cannot run | Detect the supported environment and fail closed |
| BepInEx 6 IL2CPP | Plugin loading and Harmony integration | The plugin cannot load | Document installation and validate plugin startup |
| FM UI/interop and native actions | Search, pre-population, history, retirement | Specific operations become unavailable | Resolve required members, disable unsupported operations, and report before mutation where possible |
| .NET 6 SDK | Build and automated tests | Contributors cannot build the plugin | Pin the SDK and document commands once scaffolded |
| Existing ValueScout/editor research | Payload and format guidance | Implementation must rediscover contracts | Keep research references in documentation; no runtime dependency |

---

## 9. Release Criteria

- [ ] All **Must** functional requirements are implemented and covered by passing automated tests where FM is not required
- [ ] The complete new-career journey passes for the required active-player, active-staff, and other-real-person cases
- [ ] Complete identity and playing/non-playing history match the selected source person
- [ ] The original is retired and absent from active playing/staff roles after creation
- [ ] Save, reload, and Continue preserve every checked result
- [ ] Empty, ineligible, unsupported, and failed-action paths have observable outcomes
- [ ] All non-functional requirements in section 7 are measured and met
- [ ] Added UI passes the native keyboard and scaling checks
- [ ] Observed retired-person media appearances are documented as known immersion limitations
- [ ] [ARCHITECTURE.md](./ARCHITECTURE.md) lists every known gap between the shipped system and the intended architecture
- [ ] CI runs the automated test, typecheck/build, and lint/format checks recorded in `AGENTS.md`

---

## 10. Open Questions

None. Technical contracts that still need live discovery are covered by the linked feature Build Orders rather than unresolved product decisions.

---

## Maintenance

- **Keep IDs stable.** Never renumber a requirement; retire it with a strikethrough and a note so references in specs, tests, and PRs stay valid.
- **Push detail down.** Feature-level data, rules, and acceptance cases live in the linked feature spec.
- **Push purpose up.** Changes to product purpose, users, or scope boundaries are made in [CONCEPT.md](./CONCEPT.md) first.
- **Reconcile on ship.** Mark delivered requirements when 0.1.0 ships and start the next release's goals from section 2.
