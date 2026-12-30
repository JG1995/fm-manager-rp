# Feature: Existing-Person Manager

## Open Questions

None.

## 1. Executive Summary

**High-Level Goal:** Let a player start a new FM27 career as an existing real person by transferring that person's identity and history to a new human manager, then retiring the original through FM's native action.

**Context:** The feature lives inside manager creation. It consumes the real people available to the new career and their identity/history, drives FM's manager-persona and creation flow, and then uses the loaded career to retire and verify the original. No companion application or existing-save editor is involved.

**Non-Goals:** Existing saves, generated people, multiplayer, full football-profile copying, media suppression, original-person renaming, hard deletion, original-record reuse, and direct structural memory/save edits.

**Requirements Covered:** `FR-001`, `FR-002`, `FR-003`, `FR-004`, `FR-010`, `FR-011`, `FR-020`, `FR-021`, `FR-022`, `FR-030`, `FR-031`, `FR-032`, `UC-01`, `UC-02`, `UC-03`, `UC-04`; quality requirements `NFR-01` through `NFR-07` from [PRD.md](../PRD.md).

## 2. Information Architecture (The "Memory Bank")

### User Inputs

- **Search text:** Text used to filter eligible real people available to the new career; blank search presents the default browsable result state rather than an error.
- **Selected original UID:** The stable FM identifier of the person the user selected, revalidated against the live new-career source before use.
- **Selection confirmation:** Applies the previewed person to manager creation; cancellation returns without changing the manager or original.
- **Ordinary manager choices:** FM's existing manager-creation inputs remain available and keep their normal validation and attribute behavior.
- **Interrupted-retirement retry:** Explicit user confirmation is required before retrying an unfinished retirement recovered from the local journal.

### Displayed Data

- **Search results:** Eligible people with enough identity and current-role context to distinguish them; generated, human-managed, and unreadable people are excluded.
- **Selection preview:** The selected person's name, identity details, current/last known role, and complete playing/non-playing history available to the feature.
- **Eligibility and empty states:** Why a person cannot be selected, or that no eligible people match the search.
- **Operation state:** Selection applied, manager created, retirement pending/verified, and any partial or failed outcome in plain language.
- **Residual media observations:** During acceptance, the original UID, new manager UID, save, game build, and reproduction steps for any post-retirement media appearance.

### Persistent Data

Persistence is split between FM's career and a minimal local journal:

- **FM career:** The new human manager's identity and playing/non-playing history, the new manager UID, and the original's retirement state are persisted by FM in the save.
- **Pending operation:** Before manager finalization, an atomic journal under the user's local application-data directory stores the journal version, game build, original UID, operation state, and timestamps. The new manager UID is added when known.
- **Outcome diagnostics:** Local diagnostic records retain operation outcomes and enough identifiers to investigate failures and residual media, without storing full history or a database dump.
- **Recovery:** A pending marker is cleared after verified success. On reload, matching live UIDs/identities are required before the user can retry retirement; stale or corrupt journal state disables recovery and produces an error.
- **The system must NOT persist** full person database exports, copied history in the journal, network telemetry, or unrelated save contents.

## 3. The User Journey (Step-by-Step)

### Become an existing person

1. **Entry Point:** During new single-player manager creation, the user opens the native existing-person selector.
2. **Search:** The user enters text or browses eligible real people available to the new career.
3. **Preview:** The user selects a result and reviews the identity and complete playing/non-playing history.
4. **Apply:** The user confirms; the mod journals the original UID and populates supported manager fields without locking them.
5. **Review:** The user can adjust ordinary manager choices and then completes FM's normal validation and career creation.
6. **Manager verification:** The mod identifies the new human-manager UID and verifies the transferred identity/history before starting retirement.
7. **Original retirement:** For an active original, the mod sends FM's native `PersonRetire` action on the required thread. An already-retired original is skipped.
8. **Success State:** Readback confirms the controlled manager and the original's inactive/retired state; the pending marker clears. Save, reload, and Continue preserve the result.

### Recover an interrupted operation

1. **Entry Point:** The plugin loads with a pending operation journal.
2. **Match:** It resolves the journal against the loaded career, original UID, new manager UID, and expected identities.
3. **User decision:** A match tells the user that retirement did not finish and offers an explicit retry; a mismatch disables recovery and reports the stale operation.
4. **Success State:** A confirmed retry follows the normal retirement/readback path. No unmatched or automatic retry occurs.

## 4. Logical Constraints (The "Rules of the Road")

### Eligibility

- **IF** a person is generated, a newgen, human-managed, or lacks required identity/history data, **THEN** that person is not eligible and the reason is available.
- **IF** a real person is already retired but otherwise eligible, **THEN** the person may be selected and no second retirement action is sent.
- **IF** a selected UID no longer resolves in the live new-career source, **THEN** the selection is rejected before any change.

### Field Ownership

- **IF** a field is part of the selected identity or relevant career information, **THEN** the mod may pre-populate it using the mapped source value.
- **IF** a field belongs to attributes, reputation, qualifications, tendencies, or another deferred football-profile category, **THEN** normal manager-creation rules own it in this feature.
- **IF** the user changes a pre-populated field afterwards, **THEN** FM's normal editable control behavior is preserved.

### Operation Ordering and Data Fidelity

- **IF** the original has not been captured and journaled, **THEN** manager finalization through this feature does not start.
- **IF** manager creation is cancelled or FM validation fails, **THEN** no retirement action is sent.
- **IF** the new manager UID or complete required identity/history cannot be verified, **THEN** the original is not retired and the operation is not reported complete.
- **IF** the original UID and new manager UID are equal or ambiguous, **THEN** the operation fails closed because this feature requires a separate manager record.

### Retirement and Verification

- **IF** the original is already retired, **THEN** retirement is skipped and the existing state is verified.
- **IF** FM rejects, ignores, or cannot confirm retirement, **THEN** the operation remains pending/failed and the user is told the original may still be active.
- **IF** retirement cannot be verified, **THEN** the mod does not rename, delete, or directly mutate the original as a fallback.

### Compatibility and Recovery

- **IF** the build, required interop member, source layout, or action contract is unsupported, **THEN** the feature disables the affected operation and reports the incompatibility.
- **IF** a recovered journal does not match both UIDs and expected live identities, **THEN** no retry is offered and no mutation occurs.
- **IF** any structural change is required, **THEN** it is performed through FM on its required thread, never through direct structural memory or save-file writes.

## 5. Negative Paths & Edge Cases (The "What-Ifs")

### Error Handling

- **Unsupported build or missing interop member:** Disable the operation before manager finalization where possible and show a compatibility error.
- **Unreadable or incomplete selected person:** Reject selection without changing manager fields or the original.
- **History transfer incomplete:** Keep the original active, report that the manager is not a complete copy, and do not claim success.
- **Retirement rejected or unconfirmed:** Leave a pending/failed outcome, report that the original may remain active, and offer the normal explicit retry path when identities match.
- **Journal read/write failure:** Do not start manager finalization; report that safe recovery is unavailable.

### Empty States

- **Blank search:** Show the default eligible browse state, not an error.
- **No matching eligible people:** Show a no-results state and keep the current manager unchanged.
- **Person without playing or non-playing history:** Show the relevant history section as empty; an empty history is valid when the source itself is empty, which is different from unreadable history.

### Boundary Cases

- **Active player, active staff member, and another eligible real person:** All follow the same source verification and lifecycle contract; these are the required acceptance matrix cases.
- **Already-retired real person:** Selection is allowed when data is readable, and retirement is skipped.
- **Same name as another person:** Selection and verification use UID, not name.
- **Unicode names and club/history text:** Values are transferred without lossy conversion.
- **Customized new-career data:** A selection must resolve in the live new-career source; an offline-only UID is rejected.

### Interruptions

- **Manager creation cancelled:** The pending operation is abandoned without retirement.
- **FM exits before manager creation:** No retirement occurs; on the next load, the uncreated operation is marked abandoned and its pending journal is cleared.
- **FM exits after manager creation but before retirement:** The journal enables explicit matched-identity retry on the next load; no automatic retry occurs.
- **Game update between attempts:** Compatibility is revalidated before any retry.
- **Retired original later appears in media:** Record the observed case for immersion work; this alone does not roll back or fail an otherwise verified MVP operation.

## 6. Interface & Interaction (The "Look and Feel")

The feature uses FM's native manager-creation controls, focus behavior, keyboard navigation, and scaling. It does not introduce a separate visual design system or companion window.

### Visual Style

Uses FM's existing manager-creation components and interaction conventions. [DESIGN.md](../DESIGN.md) remains unchanged unless a later feature introduces custom visual design.

### Layout

- An existing-person action sits within the manager-creation flow.
- A native selector provides search, results, and an identity/history preview before confirmation.
- Applying a selection returns to the ordinary manager fields for review and editing.
- Progress and errors identify whether manager creation, retirement, or recovery is in progress; no silent background mutation is presented as complete.

### Copywriting

- **Selection action:** Clearly communicates choosing an existing person, such as “Use Existing Person”; the exact label is not contractual.
- **Empty results:** Communicates that no eligible real people match, not that the database failed.
- **Retirement failure:** States that the new manager exists but the original may still be active; it does not say the operation succeeded.
- **Recovery prompt:** Identifies the unfinished manager/original pair and requires explicit confirmation before retrying retirement.

## 7. Acceptance Criteria (The "Mission Accomplished" Checklist)

- **AC-1:** Inside manager creation, the user can search eligible real people, see no generated/human-managed/unreadable results, and preview the selected identity and playing/non-playing history; blank and no-result searches have explicit states. (`FR-001`, `FR-002`, `FR-003`, `UC-01`, `UC-02`)
- **AC-2:** Applying a selection pre-populates the supported identity/career fields correctly, leaves ordinary controls editable, and preserves FM validation and user edits. (`FR-004`, `FR-010`, `UC-01`)
- **AC-3:** For the active-player, active-staff, and other-real-person matrix, the created human manager has a distinct UID, the selected identity, complete playing/non-playing history, and attributes/football-profile values produced by normal manager rules rather than wholesale copying. (`FR-011`, `UC-01`)
- **AC-4:** After manager verification, an active original is retired once through FM and has no active playing/staff role; an already-retired original receives no second action; rejected or unconfirmed retirement is never reported as success. (`FR-020`, `FR-021`, `FR-022`, `UC-03`, `UC-04`)
- **AC-5:** Manager identity/history and original retirement remain correct after save, reload, and Continue, and a crash before retirement can only be retried through an explicit matching-identity recovery flow. (`FR-030`, `UC-01`, `UC-03`)
- **AC-6:** Unsupported builds, missing interop, invalid data, journal failures, and unmatched recovery state fail closed with visible errors, no false success, no network transmission, and no direct structural writes. (`FR-031`, `UC-04`, `NFR-02`, `NFR-03`, `NFR-04`, `NFR-06`)
- **AC-7:** Every original-person media appearance observed during the acceptance matrix is documented with game build, save, UIDs, and reproduction steps without being treated as a failed MVP creation. (`FR-032`, `UC-03`)
- **AC-8:** Supported text searches produce usable results within 2 seconds on the documented reference machine; the selector works keyboard-only at supported UI scales and preserves Unicode text. (`NFR-01`, `NFR-05`, `NFR-07`)

## 8. Build Order

1. **First architecture and toolchain:** Create a .NET 6 solution with a game-independent core, a BepInEx 6 IL2CPP adapter, and a test project. Pin the SDK and establish restore, build/typecheck, unit-test, lint/format, and CI commands; update `AGENTS.md`. This delivers no acceptance criterion and is needed by every later step.
   - Establish [ARCHITECTURE.md](../ARCHITECTURE.md) rules 1 and 8: core dependencies point away from FM, and the runtime has no companion or network service.
   - Establish rules 2 and 3 with a main-thread native-action dispatcher and no process-memory write API.
   - Establish rules 4–6 with the lifecycle state machine, readback outcomes, and fail-closed compatibility seam.
   - Establish rules 7 and 10 with live-source authority and the atomic minimal operation journal.
   - Establish rule 9 by choosing FM-native controls rather than a new UI framework.
   - Record the decisions to use native retirement, a separate manager, live new-career data, local-only recovery, and deferred media cleanup. CI starts with the first unit-test scaffold.

2. **Capture native contracts:** Adapt the existing spike-recording approach to capture manager creation, person search, detailed history, and `PersonRetire` on a disposable FM installation/save. Implement versioned readers and sanitized synthetic fixtures for the observed contracts; unknown members/layouts fail closed. This delivers no acceptance criterion and is needed by steps 3–9. Handles the discovery parts of **Compatibility and Recovery** and **Boundary Cases**.

3. **Prove one hard-coded vertical slice:** Without building the general picker, create one disposable real-person manager, transfer identity/history, retire the original, and verify save/reload/Continue. Include a cancelled-creation check that sends no retirement. This research-quality proof delivers no full acceptance criterion; it unblocks the production implementation in steps 4–9 and exercises **Operation Ordering and Data Fidelity**, basic **Retirement and Verification**, and **Manager creation cancelled**.

4. **Build the native selector:** Add the manager-creation action, search, eligible results, identity/history preview, blank/no-result states, keyboard behavior, and Unicode display. Delivers **AC-1** and **AC-8**. Handles **Eligibility**, **Blank search**, **No matching eligible people**, **Same name as another person**, and the search/performance/accessibility requirements.

5. **Apply a selection to manager creation:** Map the selected identity/career fields into the persona, preserve ordinary editability and FM validation, and journal the selected original before finalization. Delivers **AC-2**. Handles **Field Ownership**, FM-validation failure, and **Unicode names and club/history text**.

6. **Generalize manager creation and history transfer:** Replace the hard-coded mapping with the complete real-person source adapter and playing/non-playing history writer. Verify distinct UIDs and normal manager-owned football fields for the full active-player, active-staff, and other-real-person matrix. Delivers **AC-3**. Handles **Operation Ordering and Data Fidelity**, **Active player, active staff member, and another eligible real person**, **Customized new-career data**, **Person without playing or non-playing history**, **Unreadable or incomplete selected person**, and **History transfer incomplete**.

7. **Implement native retirement and verification:** Retire only after manager verification, skip already-retired originals, read back active/inactive state, and expose rejected/unconfirmed outcomes without deletion or renaming. Delivers **AC-4**. Handles **Retirement and Verification**, **Already-retired real person**, and **Retirement rejected or unconfirmed**.

8. **Add persistence, recovery, and compatibility hardening:** Complete the atomic journal, matched-identity explicit retry, interruption handling, unsupported-build/member behavior, and save/reload/Continue acceptance checks. Delivers **AC-5** and **AC-6**. Handles **Compatibility and Recovery**, **FM exits before manager creation**, **FM exits after manager creation but before retirement**, **Game update between attempts**, **Journal read/write failure**, and **Unsupported build or missing interop member**.

9. **Complete the acceptance matrix and immersion record:** Run the full required journeys, record residual original-person media appearances with reproduction details, and document known limitations and any architecture gaps. Delivers **AC-7**. Handles **Retired original later appears in media** and supplies the release evidence for [PRD.md](../PRD.md).
