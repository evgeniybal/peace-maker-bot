# User Registration & Persistent Sessions — Design Spec
**Date:** 2026-06-03
**Status:** Approved (revised)

---

## 1. Overview

Add user accounts (magic link auth) and persistent relationship projects so couples can run as many mediation sessions as needed, with the AI accumulating knowledge across all of them.

Two parallel knowledge structures grow throughout the relationship:

- **User Profile Wiki** — personal portrait of each user (emotional patterns, needs, communication style). Private. Grows from every session and optionally from imported conversation history.
- **Project History Wiki** — the arc of the relationship (themes, agreements, evolution across rounds). Shared between both partners (synthesis only — no private details).

Both are native Obsidian `.md` files, downloadable as a vault at any time.

**Core principle:** The wiki starts building from the **first session** — no import required. Import (issue #22) is enrichment, not a prerequisite.

---

## 2. Data Model

### New tables

**`Users`**
| Column | Type | Notes |
|---|---|---|
| `Id` | Guid PK | |
| `EmailHash` | string | SHA-256 of lowercase email — never plaintext |
| `CreatedAt` | DateTime | |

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
| `CreatedAt` | DateTime | |

### Modified tables

**`Sessions`** — add:
- `RelationshipId` Guid? → Relationship (nullable — legacy anonymous sessions remain valid)

**`Participants`** — add:
- `UserId` Guid? → User (nullable — legacy anonymous sessions remain valid)

### Constraints
- A `User` can appear in at most one `Active` or `Pending` relationship at a time (as initiator or partner)
- `InviteToken` can only be accepted once
- Both users must have no active relationship before a new relationship is created

### Wiki storage (filesystem, not DB)

```
/data/wikis/
  users/
    {userId}/                    ← User Profile Wiki
      index.md
      patterns/
      needs/
      values/
      sessions/                  ← personal coaching summary per round
      imported/                  ← enriched from import (issue #22)
      archived/
  projects/
    {relationshipId}/            ← Project History Wiki
      index.md
      rounds/
        round-01-2026-05-10.md
        round-02-2026-06-03.md
      themes/
      agreements/
        active.md
        resolved/
      evolution/
      archived/
```

No encryption. Both `mediator-api` and `mediator-ai` share the volume.

**pgvector index** (`wiki_node_index` table) stores file path + embedding per node — used for semantic search, fully rebuildable from files.

```
wiki_node_index
  id          Guid
  owner_type  enum  (user | project)
  owner_id    Guid
  file_path   string
  title       string
  tags        text[]
  embedding   vector(1536)
  archived    bool
  updated_at  DateTime
```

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
5. Return `200 OK` always (no user enumeration)

### Verify link
```
GET /api/auth/magic?token=<guid>
```
1. Validate token (not expired, not used) → mark `Used = true`, delete `UserEmail`
2. Return signed JWT (`userId` only, 1h expiry) + set httpOnly refresh token cookie (7 days, rotated on each use)

### JWT claims
```json
{ "sub": "<userId>", "exp": "<unix timestamp>" }
```
No email, no name. All identity resolved server-side.

### Refresh / Logout
```
POST /api/auth/refresh   → new JWT + rotated cookie
POST /api/auth/logout    → invalidate refresh token, clear cookie
```

---

## 4. Relationship & Project Flow

### Create invite
```
POST /api/relationships        (authenticated)
```
1. Verify caller has no `Active` or `Pending` relationship
2. Create `Relationship` (`Status: Pending`), generate `InviteToken` (72h TTL)
3. Return `{ inviteUrl: "https://<app>/invite/<InviteToken>" }`

### Accept invite
```
POST /api/relationships/accept/<InviteToken>      (authenticated)
```
1. Validate token — not expired, `Status == Pending`, caller ≠ initiator
2. Verify caller has no active relationship
3. Set `PartnerId`, `Status = Active`

### Start a session (authenticated)
```
POST /api/sessions             (authenticated)
```
1. Resolve `RelationshipId` from caller's active relationship
2. Determine `RoundNumber = completed sessions in relationship + 1`
3. Create `Session` linked to `RelationshipId`
4. Create two `Participant` records pre-linked to each `UserId`
5. Return session tokens — existing frontend coaching flow is unchanged

### Archive relationship
```
POST /api/relationships/archive     (authenticated)
```
Sets `Status = Archived`. User can then join or create a new relationship.

---

## 5. Wiki Lifecycle

### When wikis are created

Both wikis initialise automatically — no import needed.

**After every completed session** (`ReportsReady`), `mediator-api` calls `mediator-ai` with two jobs:

**Job 1 — Update User Profile Wiki** (runs per participant, result is private):
- Input: participant's personal coaching summary (already synthesized — not raw dialog)
- Output: new or updated nodes in `users/{userId}/sessions/round-N.md`, patterns, needs
- Example node added: `patterns/withdraws-when-overwhelmed.md`

**Job 2 — Update Project History Wiki** (runs once per session, result is shared):
- Input: `SharedOutput` from the session
- Output: new `rounds/round-N.md`, updated `themes/`, updated `agreements/active.md`
- Example: `themes/communication-fatigue.md` gets a new `last_seen` date and updated description

### Node format (both wikis)

Every node is self-contained for LLM consumption — readable in isolation without following links:

```markdown
---
type: pattern
tags: [avoidance, stress, communication]
confidence: high
first_seen: 2026-05-10
last_updated: 2026-06-03
rounds: [1, 2]
---
# Withdraws When Overwhelmed
When under sustained pressure, tends to disengage from conflict rather than engage.
Seen as: shorter responses, postponing difficult conversations, physical withdrawal.
Related: [[need-for-space]], [[communication-fatigue]]
```

### Auto-cleanup (WikiMaintenanceAgent)

Runs after each wiki update:
- **Deduplication:** semantically similar nodes (cosine > threshold) → merge, keep highest confidence
- **Staleness:** patterns resolved in latest session → move to `archived/`, not deleted
- **Contradiction:** if new session contradicts an existing node → LLM rewrites it, updates `confidence` and `last_updated`
- **Never silently deletes** — only archives or flags for user review

### Import enrichment (optional, issue #22)

Users can optionally import existing conversation history from ChatGPT, Gemini, or any AI tool (`.txt` / `.md` format). This is not required — the wiki starts building from sessions immediately. Import is an enrichment path for users who have prior history they want to bring in.

When a user imports:
- Processing pipeline extracts themes, events, emotional patterns
- Nodes written to `users/{userId}/imported/`
- Merged into main profile wiki via same cleanup pipeline
- Raw import file is not stored — only the processed wiki output

Import is designed and built in parallel with this feature (issue #22), not deferred. It is accessible via `/profile` → "Import conversation history".

---

## 6. AI Context Injection

When `CoachAgent` starts a new session:

```
System prompt sections:

[User Profile Context]
  → Top-N nodes from users/{userId}/ via pgvector semantic search
  → Query: "what matters most to this person, their patterns and needs"

[Relationship History Context]
  → All of projects/{relationshipId}/rounds/ (compact, one paragraph each)
  → Top recurring themes from projects/{relationshipId}/themes/
  → Current active agreements from projects/{relationshipId}/agreements/active.md
```

**Injection strategy:**
- Profile wiki < 50 nodes → inject all
- Profile wiki ≥ 50 nodes → semantic search, top-5 most relevant
- Project history → always inject in full (bounded by number of rounds × ~200 tokens each)

Partner's profile wiki is **never** injected into the other partner's session — only the shared Project History Wiki is visible to both.

---

## 7. Email Sending

Configured via env vars:
```
MAGIC_LINK_EMAIL_PROVIDER=resend    # or smtp
MAGIC_LINK_FROM=noreply@<domain>
RESEND_API_KEY=<key>
SMTP_HOST / SMTP_PORT / SMTP_USER / SMTP_PASS
```

Email contains only the magic link — no PII in subject line.

---

## 8. Frontend — New Pages

| Route | Purpose |
|---|---|
| `/login` | Email input → sends magic link. Same screen for new and returning users. |
| `/auth/magic?token=` | Silent validation → redirect to `/dashboard` |
| `/dashboard` | Invite partner / await acceptance / start new round / view project timeline |
| `/invite/<token>` | Accept invite (redirects to `/login?redirect=...` if not authenticated) |
| `/project` | Timeline of all rounds, active agreements, Download project wiki button |
| `/profile` | User's personal profile wiki summary, Download profile wiki button |

**Existing pages** (`/coaching`, `/waiting`, `/joint`, `/reports`) are unchanged.

---

## 9. Download

```
GET /api/wiki/profile/download    → zip of /data/wikis/users/{userId}/
GET /api/wiki/project/download    → zip of /data/wikis/projects/{relationshipId}/
```

Both zips open directly in Obsidian as a vault.

---

## 10. Migration & Backward Compatibility

- Existing anonymous sessions remain valid — `RelationshipId` and `UserId` are nullable
- No forced migration of existing data
- Anonymous session creation kept for now, can be deprecated later

---

## 11. Parallel Work (issue #22)

Built alongside this feature, not after:

| Feature | Notes |
|---|---|
| Import UI (`/profile` → "Import conversation history") | Optional for users, always available |
| Format detection (ChatGPT JSON, Gemini `.txt`, plain `.md`) | |
| Import processing pipeline in `mediator-ai` | |
| Incremental merge into User Profile Wiki | |
| `WikiMaintenanceAgent` (dedup, staleness, contradiction) | Also runs after session updates |

See issue #22 for full deep design of the import pipeline.

## 12. Out of Scope

| Feature | Decision |
|---|---|
| Client-side encryption for wiki | Deferred — can add later without format changes |
| Multiple relationships per user | Will not implement |
