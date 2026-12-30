# Feature: Existing-Person History

## Open Questions

None.

## 1. Executive Summary

**High-Level Goal:** Transfer the selected real person's complete playing and non-playing history to the new human manager and verify it before the original can be retired.

**Context:** This feature follows [Existing-Person Selection](existing-person-selection.md), which supplies a distinct human manager, the original UID, and an `IdentityVerified` operation journal. It reads the unchanged original again, writes history through FM's mechanisms, and marks the operation `HistoryVerified` for [Retire Original Person](retire-original-person.md).

**Non-Goals:** Person-selection UI, manager identity creation, retirement, full football-profile copying, existing saves, generated people, hard deletion, original-record reuse, and direct structural memory/save edits.

**Requirements Covered:** `FR-012`, `FR-030`, `FR-031`, `UC-01`, `UC-04`; quality requirements `NFR-02`, `NFR-03`, `NFR-04`, `NFR-06`, and `NFR-07` from [PRD.md](../PRD.md).

## 2. Information Architecture (The "Memory Bank")

### User Inputs

- **Pending identity operation:** The original UID, new manager UID, game build, and operation state supplied by the selection feature; no new person selection is allowed here.
- **History retry confirmation:** After a failed or interrupted transfer, explicit user confirmation is required before retrying against matching live identities.

### Displayed Data

- **Transfer state:** Reading, writing, verifying, `HistoryVerified`, or the specific failed stage.
- **History summary:** Playing and non-playing entry counts for progress and verification, with empty histories distinguished from unreadable ones.
- **Failure information:** Whether the original could not be read, history could not be written completely, or readback did not match; the original is always reported as unchanged.

### Persistent Data

- **FM career:** The new human manager's complete playing and non-playing history is persisted by FM.
- **Operation journal:** The existing journal advances from `IdentityVerified` to `HistoryVerified`, or records a failed/interrupted history stage. It stores identifiers and outcomes, not history rows.
- **Outcome diagnostics:** Local records retain source/target UIDs, entry counts, game build, and mismatch details needed to reproduce failures.
- **The system must NOT persist** copied history in the journal, full database exports, network telemetry, or unrelated save contents.

## 3. The User Journey (Step-by-Step)

### Transfer and verify history

1. **Entry Point:** The selection feature has produced an `IdentityVerified` manager and the original remains unchanged.
2. **Match:** The mod revalidates the game build, original UID, new manager UID, and expected identities against live state.
3. **Read:** It reads the original's complete playing and non-playing history, treating a genuinely empty source history as valid.
4. **Write:** It transfers both histories through FM's supported mechanisms without changing manager-owned football fields.
5. **Verify:** It reads the new manager's histories back and compares every source row and reference with the target.
6. **Success State:** The journal advances to `HistoryVerified`; save, reload, and Continue preserve the histories, and the operation becomes eligible for the retirement feature.

### Retry a failed or interrupted transfer

1. **Entry Point:** A pending journal identifies a failed or interrupted history stage.
2. **Match:** The mod revalidates both UIDs and identities and checks compatibility again.
3. **User decision:** The user explicitly confirms retry; unmatched state never offers one.
4. **Success State:** The normal complete-write/readback path finishes and marks `HistoryVerified`. Partial or unknown target history is never presented as verified.

## 4. Logical Constraints (The "Rules of the Road")

### Source Matching

- **IF** the journal is not `IdentityVerified` or the original/new manager identities do not match live state, **THEN** no history write or retry occurs.
- **IF** the original UID and new manager UID are equal or ambiguous, **THEN** the operation fails closed.
- **IF** the original is unavailable for reading, **THEN** the operation fails without advancing to retirement.

### History Fidelity

- **IF** a source playing or non-playing history is genuinely empty, **THEN** an empty target history is valid and distinct from an unreadable source.
- **IF** any required source row, club/division reference, date, statistic, or Unicode text cannot be mapped, **THEN** the transfer is incomplete and cannot be reported as `HistoryVerified`.
- **IF** readback differs from the source, **THEN** the operation remains failed/pending and the original remains unchanged.
- **IF** a retry occurs, **THEN** it must finish as one completely verified target state, not append duplicate rows to an unknown partial result.

### Field Ownership and Mutation

- **IF** a field belongs to attributes, reputation, qualifications, tendencies, or another deferred football-profile category, **THEN** history transfer does not change it.
- **IF** history must be written, **THEN** FM's own UI/edit/native mechanisms perform the change on the required thread; direct structural memory or save-file writes are forbidden.
- **IF** history is not `HistoryVerified`, **THEN** no retirement action is sent by this or any later feature.

### Compatibility and Recovery

- **IF** the build, history layout, required interop member, or write contract is unsupported, **THEN** the feature disables the operation and reports the incompatibility.
- **IF** the journal cannot record the pending stage safely, **THEN** no history write starts.
- **IF** a recovered operation does not match both UIDs and expected identities, **THEN** no retry is offered and no mutation occurs.

## 5. Negative Paths & Edge Cases (The "What-Ifs")

### Error Handling

- **Unsupported build or history contract:** Disable the operation before writing and show a compatibility error.
- **Original source unreadable:** Keep the original unchanged and do not start a target write.
- **History write incomplete:** Report an incomplete transfer, retain pending/failed state, and never advance to retirement.
- **History readback mismatch:** Report the mismatch and require a complete verified retry rather than accepting partial fidelity.
- **Journal read/write failure:** Do not start the history write; report that safe continuation is unavailable.

### Empty States

- **No playing history:** Show zero playing entries and continue when the source is confirmed empty.
- **No non-playing history:** Show zero non-playing entries and continue when the source is confirmed empty.
- **No history rows returned unexpectedly:** Treat this as unreadable unless the source adapter explicitly proves that both histories are empty.

### Boundary Cases

- **Active player, active staff member, and another eligible real person:** These are the required transfer acceptance matrix cases.
- **Person with one empty history category:** The empty category remains empty while the other is transferred completely.
- **Unicode names and club/history text:** Values and references survive without lossy conversion.
- **Customized new-career data:** Source references must resolve in the live new-career source; offline-only records are not guessed or substituted.

### Interruptions

- **FM exits before history writing:** The journal remains `IdentityVerified`; an explicit matched-identity retry is required.
- **FM exits during writing or verification:** The operation remains pending and cannot advance until a complete verified retry finishes.
- **Game update between attempts:** Compatibility is revalidated before any retry.
- **User cancels retry:** The pending state remains unchanged and the original is not retired.

## 6. Interface & Interaction (The "Look and Feel")

History transfer runs within the existing native operation flow. Progress, errors, and recovery prompts use FM-native controls and keyboard/focus behavior; there is no separate history editor or companion window.

### Visual Style

Uses the same native components established by [Existing-Person Selection](existing-person-selection.md). [DESIGN.md](../DESIGN.md) remains unchanged.

### Layout

- Progress identifies reading, writing, and verification rather than showing an indeterminate generic success spinner.
- Entry counts summarize verification without requiring a new full-history editor.
- Retry appears only for a compatible pending operation with matching live identities.

### Copywriting

- **Incomplete transfer:** States that history is not complete and the original has not been retired.
- **Empty history:** Uses neutral zero-entry wording rather than an error.
- **Recovery prompt:** Identifies the manager/original pair and requires explicit confirmation before writing again.

## 7. Acceptance Criteria (The "Mission Accomplished" Checklist)

- **AC-1:** For the active-player, active-staff, and other-real-person matrix, every playing and non-playing history row, date, statistic, reference, and Unicode value is transferred to the distinct new manager and verified against the source. (`FR-012`, `UC-01`)
- **AC-2:** Confirmed empty histories are accepted, while unreadable, incomplete, duplicated, or mismatched transfers never reach `HistoryVerified`; the original remains unchanged and no retirement occurs. (`FR-012`, `FR-031`, `UC-04`)
- **AC-3:** Both histories survive save, reload, and Continue, and interrupted transfers can only continue through an explicit matching-identity, completely verified retry. (`FR-030`, `UC-01`)
- **AC-4:** Unsupported contracts and journal failures fail closed with visible errors, manager-owned football fields are unchanged, and no direct structural writes or network transmission occur. (`FR-031`, `UC-04`, `NFR-02`, `NFR-03`, `NFR-04`, `NFR-06`, `NFR-07`)

## 8. Build Order

1. **Capture history contracts:** Record complete playing/non-playing history reads, writes, and readback for disposable people using FM's supported mechanisms. Add sanitized synthetic fixtures and fail-closed layout/member resolution. This delivers no acceptance criterion and is needed by steps 2–5. Handles discovery for **Compatibility and Recovery** and **Customized new-career data**.

2. **Implement source parsing and mapping:** Build game-independent source models, reference mapping, complete/empty validation, and target plans for both history categories, including duplicate prevention for retries. This delivers no acceptance criterion and is needed by steps 3–5. Handles **History Fidelity**, **No playing history**, **No non-playing history**, **No history rows returned unexpectedly**, and **Unicode names and club/history text**.

3. **Prove one hard-coded history slice:** Transfer both histories for one disposable selected manager, verify every row, and confirm that normal manager-owned football fields and the original remain unchanged. This research-quality proof delivers no full acceptance criterion; it unblocks steps 4–5 and exercises **Field Ownership and Mutation** and basic **History Fidelity**.

4. **Generalize transfer and verification:** Implement the complete adapter and retry-safe write/readback flow for the required matrix, including empty categories, partial-write/readback failures, and unsupported contracts. Delivers **AC-1**, **AC-2**, and **AC-4**. Handles **Active player, active staff member, and another eligible real person**, **Person with one empty history category**, **Customized new-career data**, **Original source unreadable**, **History write incomplete**, **History readback mismatch**, **Unsupported build or history contract**, and **Journal read/write failure**.

5. **Add history persistence and recovery:** Complete matched-identity explicit retry, interruption handling, and save/reload/Continue verification. Delivers **AC-3**. Handles **Source Matching**, **FM exits before history writing**, **FM exits during writing or verification**, **Game update between attempts**, **User cancels retry**, and stale/mismatched recovery state.
