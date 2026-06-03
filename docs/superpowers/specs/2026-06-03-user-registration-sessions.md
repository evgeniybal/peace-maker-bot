# User Registration & Persistent Sessions — Design Spec
**Date:** 2026-06-03
**Status:** Approved

---

## 1. Overview

Add user accounts (magic link auth) and persistent relationship projects so couples can continue mediation across multiple sessions with AI context carried forward. Each user has one active relationship; all rounds are grouped under that relationship project.

**Privacy stance:** No passwords, no plaintext emails at rest. Magic link tokens are short-lived. Wiki stored as plain `.md` files — encryption deferred.

**Out of scope (tracked separately):**
- Conversation history import from ChatGPT/Gemini → [issue #22](https://github.com/evgeniybal/peace-maker-bot/issues/22)
- Wiki auto-cleanup agent → [issue #22](https://github.com/evgeniybal/peace-maker-bot/issues/22)

---

## 2. Data Model

### New tables

**`Users`**
| Column | Type | Notes |
|---|---|---|
| `Id` | Guid PK | |
| `EmailHash` | string | SHA-256 of lowercase email — never plaintext |
| `CreatedAt` | DateTime | |
| `ProfileWikiPath` | string? | Hook for issue #22 — path to user's wiki directory |

**`MagicLinkTokens`**
| Column | Type | Notes |
|---|---|---|
| `Id` | Guid PK | |
| `UserEmail` | string | Plaintext — deleted immediately after link is clicked |
| `Token` | Guid | The secret sent in the link |
| `ExpiresAt` | DateTime | 15 minutes from creation |
| `Used` | bool | |

**`Relationships`**
| Column | Type | Notes |
|---|---|---|
| `Id` | Guid PK | |
| `InitiatorId` | Guid → User | |
| `PartnerId` | Guid? → User | Null until accepted |
| `InviteToken` | Guid | The private link token |
| `InviteExpiresAt` | DateTime | 72 hours from creation |
| `Status` | enum | `Pending \| Active \| Archived` |
| `HistoryJson` | text | JSON array of round summaries (see Section 5) |
| `CreatedAt` | DateTime | |

### Modified tables

**`Sessions`** — add:
- `RelationshipId` Guid? → Relationship (nullable for legacy anonymous sessions)

**`Participants`** — add:
- `UserId` Guid? → User (nullable for legacy anonymous sessions)

### Constraints
- A `User` can be `InitiatorId` or `PartnerId` in at most one `Active` or `Pending` relationship at a time
- `InviteToken` can only be accepted once
- Both users must have no active relationship before a new one is created

---

## 3. Auth Flow (Magic Link)

### Request link
```
POST /api/auth/magic-link
Body: { email: string }
```
1. Lowercase + SHA-256 the email → look up `User` by `EmailHash`
2. If not found → create `User` record
3. Create `MagicLinkToken` (15 min TTL), store plaintext email temporarily
4. Send email with link: `https://<app>/auth/magic?token=<guid>`
5. Return `200 OK` (same response whether user exists or not — no enumeration)

### Verify link
```
GET /api/auth/magic?token=<guid>
```
1. Look up token — reject if not found, expired, or already used
2. Mark token `Used = true`, delete `UserEmail` from the record
3. Return signed JWT (`userId` only, 1h expiry) + set httpOnly refresh token cookie (7 days, rotated on each use)

### JWT claims
```json
{ "sub": "<userId>", "exp": "<unix timestamp>" }
```
No email, no name in JWT. All identity resolved server-side from `userId`.

### Refresh
```
POST /api/auth/refresh
```
Reads httpOnly cookie → issues new JWT + rotated refresh token.

### Logout
```
POST /api/auth/logout
```
Invalidates refresh token, clears cookie.

---

## 4. Relationship & Project Flow

### Create invite
```
POST /api/relationships        (authenticated)
```
1. Verify caller has no `Active` or `Pending` relationship as initiator
2. Create `Relationship` with `Status: Pending`, generate `InviteToken`, set `InviteExpiresAt = now + 72h`
3. Return `{ inviteUrl: "https://<app>/invite/<InviteToken>" }`

User shares this URL with their partner by any means (message, email, etc.).

### Accept invite
```
POST /api/relationships/accept/<InviteToken>      (authenticated)
```
1. Validate token exists, not expired, `Status == Pending`
2. Verify caller has no `Active` or `Pending` relationship
3. Verify caller is not the initiator (can't accept own invite)
4. Set `PartnerId`, `Status = Active`
5. Return relationship summary

### Start a session
```
POST /api/sessions             (authenticated — replaces anonymous create)
```
1. Resolve `RelationshipId` from caller's active relationship
2. Create `Session` linked to that relationship, `RoundNumber = existing rounds + 1`
3. Create two `Participant` records pre-linked to `UserId` for each user in the relationship
4. Return session tokens as before (frontend session flow unchanged)

### Archive relationship
```
POST /api/relationships/archive     (authenticated)
```
Sets `Status = Archived`. User can then create or accept a new relationship.

---

## 5. AI History Context

### Session summary (generated after each completed round)

When a session reaches `ReportsReady`, `mediator-api` calls `mediator-ai` (`POST /summarize-session`) and the `HistorySummarizer` agent reads `SharedOutput` (already synthesized — no raw private dialogs) and produces:

```json
{
  "round": 2,
  "date": "2026-06-03",
  "themes": ["communication fatigue", "unmet need for acknowledgment"],
  "agreements": ["Tuesday check-ins", "no phones at dinner"],
  "unresolved": ["work-life balance tension"]
}
```

This is appended to `Relationship.HistoryJson` (a JSON array, one entry per round).

### Injecting history into a new coaching session

When `CoachAgent` starts for a returning couple, `mediator-api` passes the history array to `mediator-ai`. The coach system prompt receives:

```
Previous rounds:
- Round 1 (2026-05-10): Themes — communication fatigue. Agreements — Tuesday check-ins.
- Round 2 (2026-06-03): Themes — acknowledgment needs. Unresolved — work-life balance.
```

The coach can reference patterns without ever seeing raw prior dialogs.

**Hook for issue #22:** If `User.ProfileWikiPath` is set, the most relevant wiki nodes are fetched via pgvector semantic search and appended as an additional `wiki_context` block in the coach prompt.

---

## 6. Wiki Storage (foundation for issue #22)

Wiki stored as native Obsidian `.md` files on a Docker volume — no encryption.

```
/data/wikis/{userId}/
  index.md
  themes/
  patterns/
  needs/
  events/
  sessions/
  archived/
```

**pgvector index** (`wiki_node_index` table) stores embeddings derived from files — used for semantic search, rebuildable at any time from the files themselves.

**Download:** `GET /api/wiki/download` → zip of user's directory, opens directly in Obsidian.

Both `mediator-api` and `mediator-ai` share the volume. Full wiki design is in issue #22.

---

## 7. Frontend — New Pages

| Route | Purpose |
|---|---|
| `/login` | Email input → sends magic link. Same screen for new and returning users. |
| `/auth/magic?token=` | Silent validation → redirect to `/dashboard` |
| `/dashboard` | Project hub: invite partner / await acceptance / start new round / view history |
| `/invite/<token>` | Accept invite (redirects to `/login` first if not authenticated) |
| `/project` | Timeline of all rounds, agreements per round, Download wiki button |

**Existing pages** (`/coaching`, `/waiting`, `/joint`, `/reports`) are unchanged. Session creation entry point moves from anonymous `POST /api/sessions` to authenticated flow via `/dashboard`.

---

## 8. Email Sending

`mediator-api` sends magic link emails. Configured via env vars:

```
MAGIC_LINK_EMAIL_PROVIDER=resend    # or smtp
MAGIC_LINK_FROM=noreply@<domain>
RESEND_API_KEY=<key>                # if provider=resend
SMTP_HOST / SMTP_PORT / SMTP_USER / SMTP_PASS   # if provider=smtp
```

Email body contains only the magic link — no PII in subject line.

---

## 9. Migration & Backward Compatibility

- Existing anonymous sessions remain valid — `RelationshipId` and `UserId` are nullable
- No forced migration of existing data
- Anonymous session creation (`POST /api/sessions` without auth) is kept for now but can be deprecated in a future release

---

## 10. Out of Scope

| Feature | Tracked |
|---|---|
| Conversation history import (ChatGPT / Gemini → wiki) | issue #22 |
| Wiki auto-cleanup agent (`WikiMaintenanceAgent`) | issue #22 |
| LLM-friendly node format + retrieval pipeline | issue #22 |
| Client-side encryption for wiki | Deferred, no issue yet |
| Multiple relationships per user | Will not implement |
