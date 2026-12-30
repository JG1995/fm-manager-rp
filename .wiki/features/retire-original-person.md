# Feature: Retire Original Person

## Open Questions

None.

## 1. Executive Summary

**High-Level Goal:** After the new manager's identity and complete history are verified, retire the original real person through FM's native action and verify that they no longer occupy an active playing or staff role.

**Context:** This is the final MVP lifecycle feature. It consumes a `HistoryVerified` operation from [Existing-Person History](existing-person-history.md), sends `PersonRetire` only after all preconditions hold, and completes the new-career journey started by [Existing-Person Selection](existing-person-selection.md). Residual media appearances are observed for the accepted backlog, not suppressed here.

**Non-Goals:** Renaming or hard-deleting the original, suppressing media, original-record reuse, direct structural memory/save edits, existing-save support, generated people, and changes to identity/history mapping.

**Requirements Covered:** `FR-020`, `FR-021`, `FR-022`, `FR-030`, `FR-031`, `FR-032`, `UC-03`, `UC-04`; quality requirements `NFR-02`, `NFR-03`, `NFR-04`, and `NFR-06` from [PRD.md](../PRD.md).

## 2. Information Architecture (The "Memory Bank")

### User Inputs

- **Verified history operation:** The original UID, distinct new manager UID, game build, and `HistoryVerified` state supplied by the preceding features.
- **Retirement retry confirmation:** Explicit user confirmation is required before retrying a failed or interrupted retirement against matching live identities.

### Displayed Data

- **Retirement state:** Waiting for history, sending, verifying, retired/already retired, or failed/pending.
- **Outcome:** The original's active/retired state and any unresolved playing/staff role; unknown is never shown as success.
- **Recovery state:** Whether the journal matches the loaded career and can offer an explicit retry.
- **Media observations:** Game build, save, original/new manager UIDs, and reproduction details for residual post-retirement media appearances.

### Persistent Data

- **FM career:** The original's retirement state is persisted by FM alongside the already-verified manager identity/history.
- **Operation journal:** A verified successful operation clears its pending marker. Failed/interrupted operations retain the minimum identifiers and stage needed for explicit recovery.
- **Outcome diagnostics:** Local records retain retirement readback, failures, and media-observation references without full career data.
- **The system must NOT persist** full database exports, copied history in the journal, network telemetry, or unrelated save contents.

## 3. The User Journey (Step-by-Step)

### Retire and verify the original

1. **Entry Point:** The operation is `HistoryVerified`; the new manager and complete history have already passed readback.
2. **Match:** The mod revalidates compatibility, distinct UIDs, expected identities, and the original's current retirement state.
3. **Action:** For an active original, it sends FM's native `PersonRetire` action on the required thread. An already-retired original receives no second action.
4. **Verify:** It reads the original and relevant playing/staff assignments to confirm retirement and the absence of active roles.
5. **Success State:** The pending marker clears, the original is retired, and the controlled manager remains intact. Save, reload, and Continue preserve the outcome.

### Recover an interrupted retirement

1. **Entry Point:** The plugin loads with a pending retirement journal.
2. **Match:** It resolves the loaded career, original UID, new manager UID, expected identities, and current retirement state.
3. **User decision:** If the original is active and every identity matches, the user can explicitly retry; if already retired, the mod only verifies and completes. A mismatch disables recovery.
4. **Success State:** Readback confirms retirement and clears the pending marker. No automatic or unmatched retry occurs.

## 4. Logical Constraints (The "Rules of the Road")

### Preconditions

- **IF** the operation is not `HistoryVerified`, **THEN** no retirement action or retry occurs.
- **IF** the original and new manager UIDs are equal, ambiguous, or inconsistent with live identities, **THEN** the operation fails closed.
- **IF** manager identity/history verification is no longer readable, **THEN** retirement does not proceed on an assumption that it remains valid.

### Native Retirement

- **IF** the original is active, **THEN** exactly one native `PersonRetire` action is sent for that attempt through FM on its required thread.
- **IF** the original is already retired, **THEN** no second retirement action is sent and the existing state is verified.
- **IF** retirement cannot be confirmed, **THEN** the operation remains pending/failed and the user is told the original may still be active.
- **IF** a fallback is needed, **THEN** the mod reports the failure rather than renaming, deleting, or directly mutating the original.

### Completion and Recovery

- **IF** readback does not confirm retirement and absence of active playing/staff roles, **THEN** the operation is not complete and its pending marker is retained.
- **IF** a recovered journal does not match both UIDs and expected live identities, **THEN** no retry is offered and no mutation occurs.
- **IF** the original is already retired during recovery, **THEN** only verification and pending-marker cleanup occur.
- **IF** the build or required action/readback contract is unsupported, **THEN** retirement is disabled and an explicit compatibility error is shown.

### Residual Media

- **IF** the retired original later appears in media, **THEN** the observation is recorded for later immersion work and does not roll back an otherwise verified MVP operation.
- **IF** no media suppression mechanism is part of this feature, **THEN** the mod does not rename, hide, or delete the original to manufacture a cleaner result.

## 5. Negative Paths & Edge Cases (The "What-Ifs")

### Error Handling

- **Unsupported build or retirement contract:** Disable the operation before sending and show a compatibility error.
- **Retirement rejected or unconfirmed:** Retain pending/failed state, report that the original may remain active, and offer only the matched-identity retry path.
- **Original remains in an active role:** Do not complete; report the unresolved role and keep the pending marker.
- **Journal read/write failure:** Do not send retirement; report that safe recovery is unavailable.

### Empty States

- **Original already has no active role but is not marked retired:** Treat this as unverified rather than assuming retirement; use FM's retirement state and native action contract.
- **No pending operation on reload:** Show no recovery prompt and make no lifecycle change.
- **No residual media observed during acceptance:** Record that none was observed without claiming media suppression is guaranteed.

### Boundary Cases

- **Active player, active staff member, and another eligible real person:** These are the required retirement acceptance matrix cases.
- **Already-retired real person:** No second action is sent; existing retirement is verified.
- **Same name as the new manager:** Matching uses UID and identity, never display name.
- **Retirement state changes between attempts:** Re-read live state before deciding whether an action is needed.

### Interruptions

- **FM exits before retirement is sent:** The pending journal offers explicit matched-identity retry on the next load.
- **FM exits after sending but before verification:** Live retirement state determines whether retry or verification-only completion is appropriate.
- **Game update between attempts:** Compatibility is revalidated before retry or cleanup.
- **User cancels retry:** The pending state remains unchanged and no action is sent.
- **Retired original later appears in media:** Record the observation without rolling back or repeating retirement.

## 6. Interface & Interaction (The "Look and Feel")

Retirement uses the existing native operation flow. Progress, errors, and recovery prompts use FM-native controls and keyboard/focus behavior; there is no separate lifecycle editor or companion window.

### Visual Style

Uses the same native components established by [Existing-Person Selection](existing-person-selection.md). [DESIGN.md](../DESIGN.md) remains unchanged.

### Layout

- Progress identifies sending and verification separately.
- Failure states explain whether the new manager exists and whether the original remains active.
- Recovery appears only when the journal and live career match.

### Copywriting

- **Retirement failure:** States that the new manager exists but the original may still be active; it never says the operation succeeded.
- **Recovery prompt:** Identifies the manager/original pair and requires explicit confirmation before retrying.
- **Media note:** Describes residual appearances as a known immersion limitation, not as another retirement attempt.

## 7. Acceptance Criteria (The "Mission Accomplished" Checklist)

- **AC-1:** For the active-player, active-staff, and other-real-person matrix, a `HistoryVerified` active original is retired once through FM and has no active playing/staff role; an already-retired original receives no second action. (`FR-020`, `FR-021`, `UC-03`)
- **AC-2:** Rejected, unconfirmed, unsupported, or unresolved retirement is never reported as success and never falls back to renaming, deletion, direct structural writes, or network transmission. (`FR-022`, `FR-031`, `UC-04`, `NFR-02`, `NFR-03`, `NFR-04`, `NFR-06`)
- **AC-3:** Retirement and the controlled manager survive save, reload, and Continue; interrupted operations recover only through explicit matching-identity retry or verification-only completion when already retired. (`FR-030`, `UC-03`)
- **AC-4:** Every original-person media appearance observed during the acceptance matrix is documented with game build, save, UIDs, and reproduction steps without triggering a duplicate retirement or being treated as failed MVP creation. (`FR-032`, `UC-03`)

## 8. Build Order

1. **Capture retirement contracts:** Record `PersonRetire`, already-retired behavior, active-role readback, and natural retired-person cleanup on disposable careers. Implement sanitized synthetic fixtures and fail-closed action/member resolution. This delivers no acceptance criterion and is needed by steps 2–5. Handles discovery for **Native Retirement**, **Retirement state changes between attempts**, and **Game update between attempts**.

2. **Prove one hard-coded retirement:** After one verified manager/history creation, retire its active original and confirm active-role removal plus save/reload/Continue. Include an already-retired control that receives no second action. This research-quality proof delivers no full acceptance criterion; it unblocks steps 3–5 and exercises **Preconditions**, basic **Native Retirement**, and **Boundary Cases**.

3. **Implement the retirement coordinator:** Enforce `HistoryVerified` and identity preconditions, send one native action per attempt, skip already-retired originals, and verify retirement and active-role removal before completion. Delivers **AC-1**. Handles **Preconditions**, **Native Retirement**, **Active player, active staff member, and another eligible real person**, **Already-retired real person**, **Same name as the new manager**, **Retirement state changes between attempts**, and **Original already has no active role but is not marked retired**.

4. **Add failure handling, recovery, and persistence:** Implement rejected/unconfirmed outcomes, atomic pending state, matched-identity explicit retry, verification-only recovery, and save/reload/Continue checks. Delivers **AC-2** and **AC-3**. Handles **Completion and Recovery**, **Unsupported build or retirement contract**, **Retirement rejected or unconfirmed**, **Original remains in an active role**, **Journal read/write failure**, **No pending operation on reload**, **FM exits before retirement is sent**, **FM exits after sending but before verification**, **Game update between attempts**, and **User cancels retry**.

5. **Complete lifecycle acceptance and media records:** Run the full retirement matrix, record residual original-person media appearances or their absence, and document known immersion limitations without implementing suppression. Delivers **AC-4**. Handles **Residual Media**, **No residual media observed during acceptance**, and **Retired original later appears in media**; supplies release evidence for [PRD.md](../PRD.md) and reproduction cases for [BACKLOG.md](../BACKLOG.md).
