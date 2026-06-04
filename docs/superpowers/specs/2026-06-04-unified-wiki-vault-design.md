# Unified Obsidian Wiki Vault — Design

**Date:** 2026-06-04
**Status:** Approved for planning

## Problem

The generated wiki produces isolated nodes — the Obsidian graph shows no connections. Root causes:

1. **Links are guessed, not known.** The LLM invents `related_filenames` in the same call that creates the nodes, so filenames rarely match and links silently break.
2. **No hub nodes.** There is no central entry point (persona, round, index), so even correct links would form a sparse mesh, not a readable graph.
3. **Duplicates across rounds.** Each round extracts nodes blindly; round 1 creates `pattern-avoidance.md`, round 2 creates `avoidance-under-stress.md` for the same pattern. Over time the graph fills with near-duplicates, degrading both the Obsidian view and the AI context.
4. **Two disconnected wikis.** Profile wiki (`users/{id}`) and project wiki (`projects/{relId}`) are downloaded separately, so the user never sees one coherent picture of "the person through the lens of the sessions."

## Goals

- One coherent vault per user: **my persona + our shared sessions**, downloadable as a single Obsidian vault with a connected graph.
- The same structure serves as organized AI memory (persona hub = compact context for future sessions).
- Zero dead links — guaranteed by code, not by prompt.
- No duplicate nodes accumulating across rounds.

## Privacy model

- **Persona nodes** are built from private coaching summaries → visible only to their owner.
- **Session nodes** (themes, agreements, rounds) are shared by both partners.
- The downloaded vault is always **personalized**: it contains the downloader's persona + the shared sessions. Partner's persona is never included.
- **Cross-level links live only on the personal side** (`pattern-x.md → [[round-01]]`). Shared files never link to personal nodes, so they render identically (and without dead links) in both partners' vaults. Obsidian draws graph edges regardless of link direction, so the graph is still fully connected.

## Vault layout (downloaded ZIP)

```
_index.md                     ← root entry, generated at download time (deterministic, no LLM)
persona/
  persona.md                  ← persona hub (LLM-generated portrait + links to all personal nodes)
  patterns/pattern-*.md
  needs/need-*.md
  values/value-*.md
  events/event-*.md
sessions/
  rounds/round-01.md          ← round hub (summary + links to that round's session nodes)
  themes/theme-*.md
  agreements/agreement-*.md
  unresolved/*.md
  evolution/*.md
```

On-disk storage layout is unchanged (`users/{userId}/...`, `projects/{relationshipId}/...`). The unified vault is assembled at download time by the API: `users/{userId}` content → `persona/`, `projects/{relId}` content → `sessions/`, plus a generated `_index.md`.

### Graph topology

```
_index.md ── persona.md ── pattern-x.md ── round-01.md ── theme-y.md
        └─── round-01.md          (link from personal side)   └─ agreement-z.md
        └─── round-02.md ...
```

- `_index.md` → `[[persona]]`, `[[round-01]]`, `[[round-02]]`, …
- `persona.md` → all personal nodes (`[[pattern-x]]`, `[[need-y]]`, …)
- `round-NN.md` → that round's session nodes (`[[theme-y]]`, `[[agreement-z]]`, …) — shared-side links only
- Personal leaf nodes → `[[round-NN]]` where the pattern/need was observed, and to each other where meaningfully related

## Generation pipeline: two passes + code validation

Runs inside `POST /wiki/update-session` (mediator-ai), replacing the current single-pass flow.

### Pass 1 — Extraction with memory (dedup)

Before extracting nodes, read the owner's existing nodes and pass a compact catalog to the LLM:

```
EXISTING NODES:
pattern-avoidance | pattern | Avoidance under stress | retreats when confronted unexpectedly
need-safety       | need    | Need for safety        | needs predictability in physical contact
```

Prompt instruction: *if a new observation matches an existing node, reuse its exact filename (this updates the node: merge the body, raise confidence if re-confirmed); only create a new filename for genuinely new patterns.* `WikiWriter.write()` already overwrites by filename and preserves `first_seen`, so updates need no new write logic.

Applies to both `profile_summarizer` and `project_summarizer`. The 7th `related_filenames` field is **removed** from extraction prompts — linking moves entirely to pass 2.

### Pass 2 — Linker (links + hubs)

After all nodes for the round are written, one linker LLM call per owner:

**Personal linker** (per participant). Input: catalog of all the user's nodes (filename, type, title, one-line body) + list of existing round hub filenames + round number. Output:

```
PERSONA
{3–6 sentence psychological portrait of the person, in Russian}
END_PERSONA
LINKS
pattern-avoidance: need-safety round-01
need-safety: round-01
END_LINKS
```

- `persona.md` is written with the portrait as body and links to **all** personal nodes.
- Each listed node gets its links line updated (body untouched).
- Personal nodes may link to `round-NN` (cross-level, personal side only).

**Project linker** (per relationship). Input: catalog of all project nodes + round number. Output: same format but with `ROUND` hub body (3–5 sentence round summary) instead of `PERSONA`. `round-NN.md` links to that round's theme/agreement/unresolved nodes; project nodes may link to each other (e.g., agreement → the unresolved issue it addresses). Project nodes never link to personal nodes.

### Pass 3 — Code validation (deterministic)

After the linker, in Python code: build the set of valid link targets (for personal nodes: all of the user's filenames + project round hub filenames; for project nodes: all project filenames). Drop any link not in the set. Log dropped links. This guarantees zero dead links regardless of LLM mistakes.

### WikiWriter changes

- New method `update_links(owner_type, owner_id, folder, filename, links)` — rewrites only the trailing links line of an existing file, preserving frontmatter and body.
- New method `list_catalog(owner_type, owner_id) -> list[dict]` — returns `{filename_no_ext, folder, node_type, title, first_body_line}` for all non-archived nodes; used by both passes.
- Hub files (`persona.md`, `round-NN.md`) are ordinary `WikiNode`s: `persona.md` lives at the root of the user dir (folder `""`), type `persona`; round hubs stay in `rounds/`, type `round`.

## API changes

### mediator-ai

- `POST /wiki/update-session` — internally becomes two-pass (extraction with catalog → linker → validation). Request/response schema unchanged, so mediator-api's `UpdateSessionWikiAsync` call site is untouched.
- `POST /wiki/context` — `wiki_context` now starts with `persona.md` content (the portrait), followed by node bodies as today. `history_context` unchanged (round hubs, which now have richer bodies).

### mediator-api

- New `GET /api/wiki/download` — assembles the unified vault ZIP in memory: `users/{userId}/**` → `persona/`, `projects/{activeRelId}/**` → `sessions/`, generated `_index.md` at root (deterministic C# string: links to `persona` and every `round-NN` found in `sessions/rounds/`). `archived/` folders are excluded from the ZIP. Falls back gracefully: if only one side exists, include what exists; 404 only when neither exists.
- `POST /api/wiki/rebuild` — before regenerating, **delete** `users/{userId}` and `projects/{relId}` directories so stale duplicates from the old pipeline are purged. Then replay sessions in round order as today. (Round order matters now: pass-1 memory accumulates correctly.)
- Old endpoints `profile/download` and `project/download` remain but the frontend stops using them.

### mediator-web

- ProfilePage and ProjectPage: replace the two download buttons' targets with the single `GET /api/wiki/download` (`my-wiki.zip`). One "Скачать вики" button per page is enough.

## Error handling

- Linker call fails → log error, keep nodes without updated links (non-fatal; next round's linker run repairs the graph since it re-links the whole catalog).
- Linker output unparseable → same as failure: log + skip.
- Validation drops a link → warning log with the dropped target (observability into LLM link quality).
- Rebuild wipes directories only after confirming there is at least one completed session to replay.

## Testing

- **pytest (mediator-ai):** catalog formatting; linker output parsing (PERSONA/ROUND + LINKS blocks, malformed input); link validation (drops unknown targets, keeps cross-level round links for personal nodes); `update_links` rewrites links without touching body/frontmatter; two-pass orchestration with mocked LLM.
- **xUnit (mediator-api):** unified download ZIP contains `_index.md`, `persona/`, `sessions/` with correct mapping; excludes `archived/`; rebuild deletes directories before replay.
- Frontend: existing test approach (button wiring) — minimal.

## Out of scope (YAGNI)

- Dataview/plugin-dependent rendering.
- Cross-relationship persona merging (persona is global per user already — nodes accumulate across relationships naturally).
- Graph styling (colors/CSS snippets for Obsidian).
- Migration of existing wiki files on disk — rebuild regenerates everything.
