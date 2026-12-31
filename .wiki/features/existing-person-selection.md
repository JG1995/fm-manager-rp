# Feature: Existing-Person Selection

## Open Questions

None.

## 1. Executive Summary

**High-Level Goal:** Let a player select an existing real person during new-career manager creation and create a distinct human manager with that person's identity.

**Context:** This is the first of three features delivering the existing-person MVP. It establishes the plugin architecture and native manager-creation integration, reads identity and history for preview, and produces a journaled manager awaiting [Existing-Person History](existing-person-history.md). It does not retire the original; [Retire Original Person](retire-original-person.md) owns that later step.

**Non-Goals:** Writing playing/non-playing history to the new manager, retiring or renaming the original, existing saves, generated people, multiplayer, full football-profile copying, hard deletion, original-record reuse, and direct structural memory/save edits.

**Requirements Covered:** `FR-001`, `FR-002`, `FR-003`, `FR-004`, `FR-010`, `FR-011`, `FR-030`, `FR-031`, `UC-01`, `UC-02`, `UC-04`; quality requirements `NFR-01` through `NFR-07` from [PRD.md](../PRD.md).

## 2. Information Architecture (The "Memory Bank")

### User Inputs

- **Search text:** Text used to filter eligible real people available to the new career; blank search presents the default browsable result state.
- **Selected original UID:** The stable FM identifier of the selected person, revalidated against the live new-career source before use.
- **Selection confirmation:** Applies the previewed identity to manager creation; cancellation returns without changing the manager or original.
- **Ordinary manager choices:** FM's existing inputs remain editable and retain normal validation and attribute behavior.

### Displayed Data

- **Search results:** Eligible people with enough identity and role context to distinguish them.
- **Selection preview:** The selected person's identity and playing/non-playing history, including an explicit empty state when a history is genuinely empty.
- **Eligibility and errors:** Why a person or operation cannot proceed, without conflating empty data with unreadable data.
- **Operation state:** Selection applied, manager identity verified, or failed; this feature never claims that history transfer or retirement has occurred.

### Persistent Data

- **FM career:** The new human manager's selected identity and distinct UID are persisted by FM. The original remains active or already retired, unchanged by this feature.
- **Pending operation journal:** An atomic local journal stores the journal version, game build, original UID, new manager UID once known, the position of each of the two records in the career (a hint for finding them again after a reload, verified against the UID before use), operation state, and timestamps so the history feature can continue the operation.
- **Outcome diagnostics:** Local records contain failures and identifiers needed for support, not full database exports or copied history.
- **The system must NOT persist** full person database exports, copied history in the journal, network telemetry, or unrelated save contents.

## 3. The User Journey (Step-by-Step)

### Select an existing person

1. **Entry Point:** During new single-player manager creation, the user opens the native existing-person selector.
2. **Search:** The user enters text or browses eligible real people available to the new career.
3. **Preview:** The user selects a result and reviews the person's identity and playing/non-playing history.
4. **Apply:** The user confirms; the mod journals the original UID and pre-populates supported identity/career fields without locking them.
5. **Review:** The user can adjust ordinary manager choices and completes FM's normal validation and career creation.
6. **Verification:** The mod identifies the distinct human-manager UID and verifies the selected identity.
7. **Success State:** The manager and pending operation survive save/reload and Continue, the journal is marked `IdentityVerified`, and the original is unchanged. The operation is ready for the history feature.

## 4. Logical Constraints (The "Rules of the Road")

### Eligibility

- **IF** a person is generated, a newgen, human-managed, or lacks required identity/history data, **THEN** that person is not eligible and the reason is available.
- **IF** a real person is already retired but otherwise eligible, **THEN** the person may be selected; any retirement behavior belongs to the later lifecycle feature.
- **IF** a selected UID no longer resolves in the live new-career source, **THEN** the selection is rejected before any change.

### Field Ownership

- **IF** a field is part of the selected identity or relevant career information, **THEN** the mod may pre-populate it using the mapped source value.
- **IF** a field belongs to attributes, reputation, qualifications, tendencies, or another deferred football-profile category, **THEN** normal manager-creation rules own it.
- **IF** the user changes a pre-populated field afterwards, **THEN** FM's normal editable control behavior is preserved.

### Identity Creation

- **IF** the original has not been captured and journaled, **THEN** manager finalization through this feature does not start.
- **IF** manager creation is cancelled or FM validation fails, **THEN** the original remains unchanged and no completed operation is reported.
- **IF** the original UID and new manager UID are equal or ambiguous, **THEN** the operation fails closed because this feature requires a separate manager record.
- **IF** the selected identity cannot be verified on the new manager, **THEN** the operation is marked failed and is not advanced to history transfer.
- **IF** any step succeeds, **THEN** it changes only the new manager and journal; the original is not retired, renamed, deleted, or directly mutated.

### Compatibility and Recovery

- **IF** the build, required interop member, source layout, or manager-creation contract is unsupported, **THEN** the feature disables the affected operation and reports the incompatibility.
- **IF** the journal cannot be written safely before manager finalization, **THEN** the operation does not start.
- **IF** any structural change is required, **THEN** it is performed through FM on its required thread, never through direct structural memory or save-file writes.

## 5. Negative Paths & Edge Cases (The "What-Ifs")

### Error Handling

- **Unsupported build or missing interop member:** Disable the operation before manager finalization where possible and show a compatibility error.
- **Unreadable or incomplete selected person:** Reject selection without changing manager fields or the original.
- **Manager identity mismatch:** Mark the operation failed, keep the original unchanged, and do not advance to history transfer.
- **Journal read/write failure:** Do not start manager finalization; report that safe continuation is unavailable.

### Empty States

- **Blank search:** Show the default eligible browse state, not an error.
- **No matching eligible people:** Show a no-results state and keep the current manager unchanged.
- **Person without playing or non-playing history:** Show the relevant preview section as empty; an empty history is valid when the source itself is empty.

### Boundary Cases

- **Active player, active staff member, and another eligible real person:** These are the required identity-creation acceptance matrix cases.
- **Already-retired real person:** Selection is allowed when required data is readable, and the original remains unchanged.
- **Same name as another person:** Selection and verification use UID, not name.
- **Unicode names and club/history text:** Values are displayed and transferred without lossy conversion.
- **Customized new-career data:** A selection must resolve in the live new-career source; an offline-only UID is rejected.

### Interruptions

- **Manager creation cancelled:** The pending operation is abandoned without changing the original.
- **FM exits before manager creation:** On the next load, the uncreated operation is marked abandoned and its pending journal is cleared.
- **FM exits after manager creation:** The journal remains `IdentityVerified` or `IdentityVerificationFailed` according to the last verified state; no automatic history or retirement action occurs.
- **Game update between attempts:** Compatibility is revalidated before continuing any pending operation.

## 6. Interface & Interaction (The "Look and Feel")

The feature uses FM's native manager-creation controls, focus behavior, keyboard navigation, and scaling. It does not introduce a separate visual design system or companion window.

### Visual Style

Uses FM's existing manager-creation components and interaction conventions. [DESIGN.md](../DESIGN.md) remains unchanged unless a later feature introduces custom visual design.

### Layout

- An existing-person action sits within manager creation.
- A native selector provides search, results, and identity/history preview before confirmation.
- Applying a selection returns to ordinary manager fields for review and editing.
- Progress and errors distinguish identity creation from the later history and retirement stages.

### Copywriting

- **Selection action:** Clearly communicates choosing an existing person, such as “Use Existing Person”; exact wording is not contractual.
- **Empty results:** Communicates that no eligible real people match, not that the database failed.
- **Identity failure:** States that the original is unchanged and the operation is not ready for history transfer.

## 7. Acceptance Criteria (The "Mission Accomplished" Checklist)

- **AC-1:** Inside manager creation, the user can search eligible real people, see no generated/human-managed/unreadable results, and preview identity and playing/non-playing history; blank, no-result, and genuinely empty-history states are distinct. (`FR-001`, `FR-002`, `FR-003`, `UC-01`, `UC-02`)
- **AC-2:** Applying a selection pre-populates supported identity/career fields correctly, leaves ordinary controls editable, and preserves FM validation and user edits. (`FR-004`, `FR-010`, `UC-01`)
- **AC-3:** For the active-player, active-staff, and other-real-person matrix, the created human manager has a distinct UID and selected identity, attributes/football-profile values come from normal manager rules, the original is unchanged, and the journal is ready for history transfer. (`FR-011`, `UC-01`)
- **AC-4:** Manager identity, the unchanged original, and pending state survive save/reload and Continue; unsupported builds, invalid data, journal failures, and interrupted operations fail closed with visible errors, no false success, no network transmission, and no direct structural writes. (`FR-030`, `FR-031`, `UC-04`, `NFR-02`, `NFR-03`, `NFR-04`, `NFR-06`)
- **AC-5:** Supported text searches produce usable results within 2 seconds on the documented reference machine; the selector works keyboard-only at supported UI scales and preserves Unicode text. (`NFR-01`, `NFR-05`, `NFR-07`)

## 8. Build Order

1. **First architecture and toolchain:** Create a .NET 6 solution with a game-independent core, BepInEx 6 IL2CPP adapter, and test project. Pin the SDK and establish restore, build/typecheck, unit-test, lint/format, and CI commands; update `AGENTS.md`. This delivers no acceptance criterion and is needed by every later step.
   - Establish [ARCHITECTURE.md](../ARCHITECTURE.md) rules 1 and 8: the core has no FM dependencies, and the runtime has no companion or network service.
   - Establish rules 2 and 3 with a main-thread FM dispatcher and no process-memory write API.
   - Establish rules 4–6 for source capture, identity readback, and fail-closed compatibility; retirement-specific ordering is implemented by the later lifecycle feature.
   - Establish rules 7 and 10 with live-source authority and an atomic minimal journal.
   - Establish rule 9 by choosing FM-native controls. Record the decisions that this feature creates only identity, leaves the original untouched, and hands a journaled manager to the history feature. CI starts with the first unit-test scaffold.

2. **Capture selection contracts:** Record manager creation, person search, identity/history reading, and manager UID assignment on a disposable FM installation. Implement versioned readers and sanitized synthetic fixtures; unknown members/layouts fail closed. This delivers no acceptance criterion and is needed by steps 3–6. Handles discovery for **Compatibility and Recovery** and **Customized new-career data**.

3. **Prove one hard-coded identity slice:** Without the general picker, create one disposable real-person manager with selected identity, verify a distinct UID and unchanged original, and confirm save/reload. Include a cancelled-creation check. This research-quality proof delivers no full acceptance criterion; it unblocks steps 4–6 and exercises **Identity Creation** and **Manager creation cancelled**.

4. **Build the native selector:** Add the manager-creation action, search, eligible results, identity/history preview, blank/no-result/empty-history states, keyboard behavior, and Unicode display. Delivers **AC-1** and **AC-5**. Handles **Eligibility**, **Blank search**, **No matching eligible people**, **Person without playing or non-playing history**, **Same name as another person**, and the search/performance/accessibility requirements.

5. **Apply a selection to manager creation:** Map identity/career fields into the persona, preserve editability and FM validation, and journal the original before finalization. Delivers **AC-2**. Handles **Field Ownership** and **Unicode names and club/history text**.

6. **Complete identity creation and continuation:** Generalize distinct-manager creation and identity readback for the required matrix, preserve identity/original/pending state through save/reload and Continue, and implement interruption, journal, and compatibility outcomes. Delivers **AC-3** and **AC-4**. Handles **Active player, active staff member, and another eligible real person**, **Already-retired real person**, **Customized new-career data**, **Unreadable or incomplete selected person**, **Manager identity mismatch**, **Journal read/write failure**, **FM exits before manager creation**, **FM exits after manager creation**, **Game update between attempts**, and **Unsupported build or missing interop member**.
