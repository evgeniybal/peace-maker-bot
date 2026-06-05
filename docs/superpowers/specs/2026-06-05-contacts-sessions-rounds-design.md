# Contacts → Sessions → Rounds Remodel — Design

**Date:** 2026-06-05
**Status:** Approved for planning

## Problem

The current model hardwires "invite = start mediating with your one partner":

1. **One relationship per user.** `RelationshipService` rejects a second active/pending relationship in both directions. You cannot mediate with Наташа and also with Юра.
2. **Invite is consumable.** The invite token lives inside `Relationship`; re-creating an invite archives the relationship that owns the completed sessions, breaking history and the wiki (we patched the symptom in PR #27).
3. **Session = round.** A `Session` row is one full mediation cycle. There is no concept of a *topic* that takes several rounds to resolve, and no way to keep two topics open in parallel.
4. **No contact list.** The dashboard shows "the relationship", not people.

## Goals

- Invite adds a **contact** (like a banking app pair link) — it does not start a session.
- A user has many contacts; a contacts list is the home screen.
- A contact page shows the **session history** with that person; a session is a *topic* ("уборка", "отпуск") containing 1..N rounds; multiple sessions can be active in parallel.
- Either side starts a session; the other sees an in-app invitation on the contact page and joins when ready (contact = standing consent, no per-session accept).
- Completed rounds expose everything the user received: personal report, shared report, AI closing advice, agreement.
- The pair wiki survives forever (keyed by contact), rounds grouped by session.
- **Clean start:** production data is fake; old tables are dropped. Users (accounts) are kept.

## Non-goals (YAGNI)

- Email invitations (link-only; Resend stays for magic-link login).
- Per-session acceptance flow.
- Contact removal/blocking (can be added later).
- Migrating old relationships/sessions/wikis (data is fake).
- Real-time push notifications (in-app badges via polling/refresh are enough).

## Data model (mediator-api)

The current `Session` becomes `Round` — its internal machinery (ready latches,
atomic Waiting→Synthesizing transition, retry, joint flow) is unchanged. New
`Contact` and `Session` entities own the structure above it.

```
User ──< Contact >── User          permanent pair link, never archived
            │
            └──< Session            topic: "уборка", status Active|Resolved
                    │
                    └──< Round      = old Session: coaching×2 → synthesis → joint → agreement
                            ├──< Participant (token, dialogs, reports)
                            ├── SharedOutput
                            ├──< JointMessage
                            └── Agreement
```

### Contact (replaces Relationship)

| Field | Notes |
|---|---|
| `Id` | PK |
| `UserAId` | initiator, FK → Users |
| `UserBId` | nullable until accepted, FK → Users |
| `InviteToken` | Guid |
| `InviteExpiresAt` | 72h |
| `Status` | `Pending` \| `Active` (no Archived) |
| `CreatedAt` | |

Rules:
- **One contact per user pair** (unique constraint on the normalized pair once UserB is set; service-level check on accept).
- A user may have **many** contacts (the old "one active relationship" check is deleted) but only **one outstanding invite link** at a time: link invites carry no addressee, so a second simultaneous pending invite would be indistinguishable from the first. `POST /api/contacts` refreshes the existing pending one.
- Re-creating an invite while one is Pending refreshes that contact's `InviteToken`/`InviteExpiresAt` — no new row, nothing archived.
- Accept requires authentication; accepting your own invite → `invite_self` error; accepting when an Active contact already exists for the pair → idempotent success (return the existing contact).

### Session (new meaning)

| Field | Notes |
|---|---|
| `Id` | PK |
| `ContactId` | FK → Contacts |
| `Topic` | string, set by creator, required, ≤200 chars |
| `TopicSlug` | `safe_filename(topic)` stem, computed once at creation — stable wiki key |
| `Status` | `Active` \| `Resolved` |
| `CreatedById` | FK → Users (who opened the topic) |
| `CreatedAt` | |

- Multiple Active sessions per contact are allowed.
- `Resolved` is set explicitly by either participant ("Тема решена"). A resolved session is read-only history; a new concern = a new session.

### Round (renamed from Session)

| Field | Notes |
|---|---|
| `Id` | PK |
| `SessionId` | **nullable** — anonymous one-off rounds ("Разовая сессия без аккаунта") have no Session/Contact, exactly as they have no Relationship today |
| `RoundNumber` | **per session**, starts at 1 |
| `Status` | unchanged: Waiting, Synthesizing, ReportsReady, JointSession, Agreed, Failed |
| `CreatedAt` | |

`Participant`, `SharedOutput`, `JointMessage`, `Agreement` keep their shape; FK renames `SessionId` → `RoundId`. Participant tokens remain the access mechanism for the round flow (coaching/reports/joint controllers are token-based and unchanged).

- At most one round in a non-terminal status (`Waiting|Synthesizing|ReportsReady|JointSession`) per session; "Новый раунд" is offered only when the previous round is Agreed or Failed.

### Clean-start migration

One EF migration: drop `Relationships`, `Sessions`, `Participants`, `SharedOutputs`, `JointMessages`, `Agreements`; create `Contacts`, `Sessions` (new), `Rounds`, and the dependents with `RoundId`. `Users`, `MagicLinkTokens`, `RefreshTokens` are untouched. Wiki directories on the production volume are wiped manually after deploy (`rm -rf /data/wikis/*`).

## API surface (mediator-api)

### ContactsController (replaces RelationshipsController)

| Endpoint | Behavior |
|---|---|
| `POST /api/contacts` | Create Pending contact, return `{contactId, inviteToken, inviteExpiresAt}`. If caller already has a Pending contact with no UserB, refresh & return it (avoids invite litter). |
| `GET /api/contacts/invite/{token}` | **Anonymous-readable** (no auth): `{inviterName}` for the confirmation screen. 404 `invite_not_found`, 400 `invite_expired` (same error vocabulary as accept). |
| `POST /api/contacts/accept/{token}` | Auth required. Sets UserB, Status=Active. Errors: `invite_not_found`, `invite_expired`, `invite_self`, idempotent if pair already Active. |
| `GET /api/contacts` | List for current user: `{contactId, otherName, status, awaitsMe, activeSessionCount}` per contact. `awaitsMe` = any round in my sessions where my participant hasn't finished its current stage (see "awaitsMe" below). |
| `GET /api/contacts/{id}` | Contact detail: other user's name + sessions list `{sessionId, topic, status, roundCount, lastActivityAt, currentRound?}`. `currentRound` = `{roundId, roundNumber, status, myToken, startedByMe}` for the in-progress round if any (`startedByMe` lets the UI distinguish «Продолжить» from «Присоединиться»). |

**`awaitsMe` definition:** there exists a round in a session of this contact where
(`Status==Waiting` and my participant `CoachingComplete==false`) or
(`Status==ReportsReady|JointSession` and my participant `IsInJointSession==false`).
Computed via per-contact queries (acceptable at hobby scale; batch into one SQL query if contact lists grow); it powers the dashboard badge.

### SessionsController (new meaning)

| Endpoint | Behavior |
|---|---|
| `POST /api/contacts/{id}/sessions` | Body `{topic}`. Creates Session + Round 1 + two Participants (with both UserIds). Returns `{sessionId, roundId, myToken}` — creator goes straight to coaching. 404 if caller is not part of the contact (resource hiding — don't reveal foreign contacts exist). |
| `POST /api/sessions/{id}/rounds` | New round (N+1) in the session. 409 if a round is already in progress or session is Resolved. Returns `{roundId, roundNumber, myToken}`. |
| `POST /api/sessions/{id}/resolve` | Marks session Resolved. Either participant may call. 409 if a round is in progress. |
| `GET /api/sessions/{id}` | Session detail: topic, status, rounds list `{roundId, roundNumber, status, createdAt, myToken}`. |

### Round results

| Endpoint | Behavior |
|---|---|
| `GET /api/reports/{token}/results` | Lives in ReportsController (token-scoped decryption already there). For a round in `Agreed` (or `ReportsReady+` for partial view): `{roundNumber, topic, personalReport, sharedReport, closing, agreement}` — decrypted server-side for the token's owner, personal report is the **token owner's own** only. 404/409 for wrong state. |

The existing token-based controllers (`CoachingController`, `ReportsController`, `JointController`) and `SessionService` internals are renamed Session→Round but behaviorally unchanged. The anonymous `POST /api/sessions` one-off creator becomes `POST /api/rounds/anonymous`.

### Background jobs

`BackgroundJobs.RunSynthesisAsync` / `UpdateSessionWikiAsync` / `RebuildWikiAsync` keep working on rounds; wiki job args change from `relationshipId` to `contactId` + session info (below). Rebuild replays rounds grouped by session in creation order.

## Wiki (mediator-ai + WikiController/WikiVaultBuilder)

### Keying & layout

Pair wiki is keyed by `contact_id` (one wiki per pair, forever). Pair-level
patterns keep accumulating across sessions — the "psychologist's journal about
these two". Rounds are grouped under their session.

**Obsidian constraint:** node names must be unique vault-wide, so the round
filename embeds the session slug:

```
projects/{contactId}/
  темы/…                их паттерны, сквозь все сессии (unchanged)
  соглашения/…
  нерешённое/…
  эволюция/…
  сессии/уборка/уборка-раунд-01.md     ← node name "уборка-раунд-01"
  сессии/уборка/уборка-раунд-02.md
  сессии/отпуск/отпуск-раунд-01.md
users/{userId}/         persona wiki — unchanged, one per user across all contacts
```

`session_slug = safe_filename(topic)` stem (deterministic, kebab-case, Russian-friendly), computed once at session creation in mediator-api and stored on the Session row (`TopicSlug`), so it never drifts if `safe_filename` evolves.

**Slug collisions:** two sessions of the same contact may share a topic («уборка» again next month). On creation, if the slug is already taken within the contact, append `-2`, `-3`, … (`уборка-2`). Uniqueness is per contact, enforced in mediator-api at session creation.

### Contract changes (mediator-ai)

- `WikiUpdateRequest`: `relationship_id` → `contact_id`; add `session_slug: str`, `session_topic: str`; `round_number` is now per-session.
- Round hub: folder `сессии/{session_slug}`, filename `{session_slug}-раунд-NN.md`, title `Тема «{topic}» — раунд N`, tags `["раунд", session_slug]`.
- `wiki_linker` round-note references use `{session_slug}-раунд-NN`.
- **Cross-service string contract** (the pair we flagged "change together"): `api.py` round detection `folder == "раунды"` → `folder.startswith("сессии/")`; `WikiVaultBuilder` `rel.StartsWith("раунды/")` → `rel.StartsWith("сессии/")` (collect round names for `_index` from there).
- `/wiki/context`: `wiki_context` = persona nodes (unchanged); `history_context` = round notes of the **current session** (focused on the topic) **plus** pair-level `темы/` and `соглашения/` notes (cross-session pair memory — an upgrade, today coach context has no pair themes). Request gains `session_slug` to scope the rounds.
- `_index.md` in the downloaded vault links `[[персона]]` + each round node (now session-slugged names).

### WikiController

- **Download and status are contact-scoped**: `GET /api/contacts/{id}/wiki/download` (persona + that contact's sessions), `GET /api/contacts/{id}/wiki/status`. Wiki UI buttons live on the contact page.
- **Rebuild stays user-scoped** (`POST /api/wiki/rebuild`): the replay rewrites the persona wiki, which accumulates from ALL contacts — a per-contact rebuild that wipes the persona dir would destroy nodes contributed by other contacts. Rebuild replays every completed round the user participated in, across all contacts.
- The Hangfire status plumbing (PR #27/#28: monitoring API, progress params, 409 during rebuild, alreadyRunning dedupe, confirm dialog) carries over; rebuild lock stays global.
- `ResolveSessionsDirAsync` workaround dies: the contact is permanent, the dir is always `projects/{contactId}`.

## UI (mediator-web)

### Routes

| Route | Page |
|---|---|
| `/` | **Contacts list** (replaces relationship dashboard) |
| `/contacts/{id}` | **Contact page** (replaces ProjectPage) |
| `/invite/{token}` | Confirmation screen: "**{inviterName}** приглашает вас создать связь для медиации" + «Подтвердить» (login redirect flow preserved) |
| `/round/{token}` | CoachingChat (renamed from `/session/{token}`) |
| `/round/{token}/reports` | Reports |
| `/round/{token}/joint` | JointChat |
| `/round/{token}/results` | **New**: completed-round results (my report, shared report, AI closing advice, agreement) |
| `/profile` | unchanged (persona wiki download stays here) |

### Contacts list (`/`)

- Contact cards: name, status chip (Pending → «ждём принятия» + copy-link; Active), badge «ждёт тебя» when `awaitsMe`.
- «Добавить контакта» → creates invite, shows copyable link inline.
- Quick link to «Мой профиль».

### Contact page (`/contacts/{id}`)

- «Новая сессия» → topic input → POST → navigate to `/round/{myToken}`.
- Sessions list: topic, status, rounds count, last activity. Active session with an in-progress round shows «Продолжить» (my stage) or «Ольга приглашает обсудить: {topic} → Присоединиться» when the round awaits me.
- Expanded session: per-round rows; completed rounds show a single «Итоги раунда» link → `/round/{token}/results`, where the four sections (Мой отчёт / Совместный отчёт / Итоги и советы ИИ / Соглашение) render as collapsible blocks.
- «Тема решена» on the active session (confirm dialog), «Новый раунд» on a finished round.
- Pair wiki block: «Скачать вики» / «Пересоздать вики» with the existing useWiki hook pointed at contact-scoped endpoints.

### Kept flows

- Anonymous one-off session (CreateSession page) — unchanged, now creating an anonymous Round.
- Magic-link auth, profile form — unchanged.

## Testing

- **.NET:** ContactService (pair uniqueness, invite refresh not new row, accept idempotency/self/expired, многие контакты), SessionService-new (create with topic+Round1, new round gating, resolve gating), awaitsMe SQL, round results endpoint auth (token owner sees own personal report only), rename-cascade on existing 43 tests.
- **Python:** session_slug in round filenames/folders, `сессии/` contract in api.py round detection, wiki_context scoping by session_slug + pair themes inclusion, existing 88 adjusted.
- **Web:** contacts list rendering states, invite confirm screen, contact page session list, results page; existing 7 adjusted.
- **E2E (manual):** Ольга adds Эдуард by link → both see contact → Ольга starts «уборка» → Эдуард sees in-app invite → full round → both view results → round 2 → resolve → second parallel session «отпуск» → wiki rebuild → vault has `сессии/уборка/…` and `сессии/отпуск/…` with pair-level темы linking across.

## Implementation decomposition

Three plans, in order (same pattern as the registration epic):

1. **Plan A — mediator-api:** entities (Contact/Session/Round), clean-start migration, ContactsController, SessionsController, round results, rename cascade, background job args, contact-scoped WikiController.
2. **Plan B — mediator-ai:** WikiUpdateRequest contract, session-slugged round nodes, `сессии/` layout, context scoping, linker prompts.
3. **Plan C — mediator-web:** contacts list, contact page, invite confirm, `/round/...` routes, results page, useWiki re-pointing.

A and B land together behind one deploy (the wiki contract spans both); C can trail by hours since the API is the only consumer surface.
