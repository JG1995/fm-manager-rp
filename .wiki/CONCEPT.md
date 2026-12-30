# Product Concept Document: FM Manager RP

> Authority: This document owns product purpose, users, principles, and boundaries. It does not own the implementation backlog or current architecture.

---

## The Idea

FM Manager RP is a Football Manager 27 mod that lets a player begin a new career as an existing real person from the FM database. During manager creation, the player searches for that person, reviews their identity and career history, and uses those details to populate the new manager profile.

The central experience is continuity: the player should feel that they are guiding an existing football person into management, not merely creating an unrelated manager with the same name. The first release creates a separate human-manager record, transfers the selected person's identity and playing/non-playing history, and retires the original through FM's own action system after the career exists.

## Problem Statement

FM's normal manager creation flow creates a new person. It does not let the player select an existing database person as the human manager, so the selected person's identity, history, and place in the football world cannot serve as the starting point for a new career.

Manual database or save editing can approximate parts of this outcome, but those workflows are disconnected from manager creation and require specialist tools. They also leave the original person active unless the player performs additional lifecycle changes. FM Manager RP makes the desired role-playing scenario part of the ordinary new-career flow and handles the initial duplicate-person consequence for the player.

## Solution

### 1. Native person selection

Add a person-selection action to FM's manager-creation experience. The player searches the people available to the new career, sees an eligible person's identity and history, and confirms the selection without leaving FM for a companion application.

### 2. Identity and history continuity

Pre-populate the manager-creation fields with the selected person's identity and relevant career information. Transfer the person's playing and non-playing history while leaving attributes and other football-profile decisions to FM's normal manager-creation rules.

### 3. One active football incarnation

Allow FM to create the new human-manager record normally, then retire the original person through FM's own retirement action. This establishes the core role-playing experience before attempting harder immersion improvements such as media suppression or removed-record handling.

### 4. Game-owned structural changes

Use BepInEx to integrate with FM, but let FM perform structural lifecycle changes itself. The mod does not directly rewrite person graphs, save-file structures, squads, or contracts.

## Target Audience

| Segment | Description | Key Need |
| --- | --- | --- |
| **Role-playing FM players** | Single-player FM27 users who want to experience a career as a known football person | A native way to adopt that person's identity and history |
| **What-if scenario players** | Users who enjoy alternate football history, such as guiding a former player through a managerial career | A coherent transition that does not leave the original active in the football world |

## Differentiation

| Alternative | Its Strength | Our Advantage |
| --- | --- | --- |
| **Native FM manager creation** | Integrated, polished career setup | Select an existing real person and carry over identity and history |
| **Pre-game database editing** | Broad control over source data | Make the selection interactively during manager creation, with no hand-built editor file |
| **Save-file editors** | Can change an existing career | Start cleanly during a new career and let FM apply lifecycle changes through its own actions |

## Core Principles

1. **Native first:** The complete MVP journey takes place inside FM27 on Windows through a BepInEx plugin; no companion application is required.
2. **Identity over impersonation:** The mod transfers the selected person's identity and career history rather than copying only their name.
3. **Normal manager rules remain:** The mod does not wholesale-copy attributes, reputation, qualifications, tendencies, or other football-profile fields in the MVP.
4. **One active original:** Once the new human manager exists, the original is retired through FM's native action and must no longer occupy an active playing or staff role.
5. **FM owns structural mutations:** Retirement and other lifecycle operations use FM's own mechanisms, never direct structural memory or save-file edits.
6. **Fail closed:** Unsupported game builds, missing interop members, unreadable source data, and unconfirmed lifecycle actions produce a visible failure rather than a silent partial success.

## Success Looks Like

The player starts a new single-player career and opens manager creation. A new selection action lets them search the real people available to that career. They choose a person, inspect the identity and career history shown for confirmation, and apply the selection. FM's familiar manager-creation fields now describe that person, while the player can still review the ordinary manager choices.

After the player finishes setup, FM starts the career with a new human-manager record carrying the selected identity and history. The mod then asks FM to retire the original. The controlled manager remains playable, the original no longer appears in an active playing or staff role, and both outcomes remain correct after saving, reloading, and continuing the game. Any residual media references to the retired original are recorded as known immersion issues rather than hidden from the project team.

## Scope Boundaries

### In Scope (MVP)

- Windows Steam FM27 through BepInEx 6 IL2CPP
- New single-player careers
- Selection of existing real, non-generated people available to the new career
- Search and confirmation preview inside manager creation
- Identity and relevant career-field pre-population
- Playing and non-playing history transfer
- A separate human-manager record followed by native retirement of the original
- Save, reload, and Continue verification
- Explicit reporting of unsupported builds, incomplete data, and failed actions
- Documentation of residual media appearances by the retired original

### Out of Scope (MVP)

- Applying the feature to an existing save
- Generated players, newgens, and generated staff
- Wholesale transfer of attributes, reputation, qualifications, tendencies, or user-selected field mappings
- Suppressing or rewriting media comments from the retired original
- Renaming the original to improve immersion
- Hard-deleting the original or manipulating removed-record tombstones
- Reusing the original person's record as the human manager
- Direct structural memory or save-file editing
- Network games and multiplayer manager creation

## Risk Assumptions

1. **Manager-creation integration is viable.** Local interop evidence exposes manager persona and creation types, but the complete button → search → pre-populate → validate flow has not yet run in FM. A live vertical slice will test it.
2. **Detailed history can be written, not only read.** FM27 base-database playing history is decoded and validated; writing complete playing and non-playing history to the new human manager remains unproven.
3. **Native retirement is sufficient for the MVP.** FM exposes `PersonRetire`, but its payload and effects on every eligible person type still need verification. Residual media appearances are accepted for the first release and may require later work.
4. **Undocumented internals remain patch-sensitive.** FM updates can change interop members, event payloads, or lifecycle behavior. Build detection, runtime member resolution, and fail-closed behavior are required.
5. **The new-career person source can reflect the career being created.** A native person-search reference works in other FM contexts, but its behavior during manager creation must be confirmed rather than assumed from an offline database index.
