# Round Decline + Session Resolution Summary — Design

**Date:** 2026-06-05
**Status:** Approved for planning

## Problem

Two gaps in the session lifecycle (post contacts/sessions/rounds remodel):

1. **No way to decline a round.** When a partner starts a round, the other side can only join or silently ignore it — the initiator waits forever with no signal. There is also no way for the initiator to cancel a round they started by mistake.
2. **«Тема решена» produces nothing.** Resolving a session just flips a status. The natural culmination — an AI analysis of the whole journey across the topic's rounds, with consolidated agreements and forward-looking advice — is missing.

## Feature A: Round decline

### Model

- New terminal status: `RoundStatus.Declined` (joins Agreed/Failed as terminal).
- Declined rounds stay in history (row «отклонён», no results link). Session stays Active; «Новый раунд» becomes available (decline counts as finished for the in-progress gate).
- `awaitsMe` badge clears automatically (it is tied to `Waiting`).

### Rules

- Decline is allowed only while the round is `Waiting` (before synthesis; once reports exist, declining is meaningless).
- **Either participant** may decline: the invitee declines the invitation, the initiator cancels their own round. One endpoint covers both.
- No decline reason, no undo, no notifications beyond the visible status (YAGNI). A declined round is not revivable — start a new round instead.

### API

| Endpoint | Behavior |
|---|---|
| `POST /api/rounds/{token}/decline` | Token-scoped like the rest of the round flow. Sets `Declined`. 409 `round_not_waiting` if status ≠ Waiting; 404 unknown token. |

### UI (ContactPage)

- On a `Waiting` current round, next to «Присоединиться»/«Продолжить»: a quiet secondary button «Отказаться» with `window.confirm`: «Отказаться от этого раунда? {имя} увидит, что раунд отклонён. Уже написанное в коучинге будет закрыто.»
- Round history row for declined rounds: «Раунд N · отклонён».
- Status label map gains `Declined: 'Отклонён'`.

### Background jobs

`RebuildWikiAsync` / wiki eligibility are unaffected: declined rounds never reach ReportsReady, so existing status filters already exclude them.

## Feature B: Session resolution summary («Итог темы»)

### Flow

1. User clicks «Тема решена» (confirm dialog as today) → `POST /api/sessions/{id}/resolve` flips status to Resolved **immediately** (unchanged) and enqueues a Hangfire job `GenerateSessionSummaryAsync(sessionId)`.
2. The job collects, in round order, every round of the session that reached `ReportsReady|JointSession|Agreed`: decrypted shared report + closing/agreement text (if any). Declined/Failed rounds are skipped.
3. Calls new mediator-ai endpoint `POST /session/summary` with topic, names, genders, and the per-round material.
4. Stores the result encrypted on the Session row; writes a milestone node to the pair wiki.

### Summary content (LLM, Russian, addressed to both)

This is the **final report on the work done** — psychologically the most important
document of a topic. It serves three functions: consolidate the achievement (wins
fade faster than conflicts), attribute the success to the COUPLE (not the AI), and
protect against relapse. Seven sections:

1. **С чего вы начали** — honest snapshot of the starting point: the cycle they
   were stuck in at round 1. The «было→стало» contrast is the foundation of the
   sense of achievement.
2. **Путь** — how the dynamic shifted round to round (shorter for 1-round topics).
3. **Вклад каждого** ⭐ — by name, what each person did: «Евгений: назвал ревность
   вслух вместо молчаливой обиды — это требовало смелости». Each partner sees
   their effort **noticed and named in front of the other** — this is the
   "micro-gesture of appreciation" (long-standing design note) delivered through
   the AI mirror.
4. **Новые навыки пары** — what the couple now owns as a team («правило зелёного
   сигнала», различение «сюрприз-факт» vs «сюрприз-исключение») — acquired
   instruments that outlive the topic.
5. **Ваши договорённости** — all the topic's agreements in one place, concrete.
6. **Сигналы раннего предупреждения** — what the first step of the old cycle looks
   like and what to do when it knocks.
7. **Тёплое закрытие** — a short, honest (not saccharine) acknowledgment of the
   journey from the "psychologist".

**Privacy constraint:** the summary is a SHARED document, so it is built ONLY from
shared artifacts (shared reports + round closings). Personal coaching dialogs and
personal reports never feed it.

**Deferred (separate future feature):** interactive variant of §3 — before
resolving, ask each partner «что ты ценишь в том, как партнёр прошёл эту тему?»
and weave the answers into the report. Stronger, but requires both participants
at closing time.

### Model / storage

- `Session.ResolutionSummaryEncrypted: string?` — null until the job completes. One summary per session, never regenerated (YAGNI). Single-round sessions still get a (shorter) summary.
- The summary is shared (like the shared report) — no personal variants.

### Wiki

- mediator-ai's `/session/summary` writes a **milestone node** to the pair wiki (it has WikiWriter access and the slug): folder `эволюция/`, filename `решена-{session_slug}.md`, node_type `milestone`, tags `["веха", session_slug]`, body = condensed summary (essence of «Путь» + «Договорённости», one paragraph), links to the session's round nodes (`{slug}-раунд-NN`).
- Add `эволюция/` to `PAIR_CONTEXT_FOLDERS` in `/wiki/context`: a milestone is valuable coach context («эта тема уже решена, вот как») — future rounds on other topics should know about it.

### API

| Endpoint | Behavior |
|---|---|
| `POST /api/sessions/{id}/resolve` | Unchanged contract + enqueues the summary job after a successful resolve. |
| `GET /api/sessions/{id}` | Response gains `resolutionSummary: string \| null` (decrypted for members). |

mediator-ai:

| Endpoint | Body |
|---|---|
| `POST /session/summary` | `{topic, session_slug, contact_id, name_a, name_b, gender_a, gender_b, rounds: [{round_number, shared_report, closing}]}` → `{summary}`; also writes the milestone wiki node internally (it has WikiWriter access and the slug). |

### UI (ContactPage)

- Resolved session card: expandable block «Итог темы» rendered with the Markdown component.
- While `resolutionSummary` is null on a Resolved session: «Итог темы готовится…» (no polling loop needed beyond the existing page refresh patterns; a simple 10s interval on resolved-without-summary cards is acceptable).

### Failure handling

- Job has `[AutomaticRetry(Attempts = 1)]`. On final failure the session stays Resolved with summary null; the UI keeps showing «готовится…» — acceptable at hobby scale, the job can be re-enqueued manually via Hangfire if ever needed. Privacy rule holds: job args are IDs only.
- LLM call follows the house constraints: max_tokens ≥ 5000 (reasoning starvation class), retry/timeout pattern copied from report.py.

## Testing

- **.NET:** decline endpoint (Waiting→Declined, 409 on non-Waiting, either participant token works), next-round gating treats Declined as terminal, resolve enqueues job, summary job collects rounds in order / skips declined / stores encrypted, GET session exposes decrypted summary to members only.
- **Python:** `/session/summary` agent prompt structure + parse, milestone node written to `эволюция/решена-{slug}.md` with links to round stems, `PAIR_CONTEXT_FOLDERS` includes `эволюция/`.
- **Web:** decline button confirm + API call + label, resolved card shows summary (markdown) / «готовится…» when null.

## Implementation order

One branch, three layers like the remodel: api (enum+endpoints+job) → ai (agent+endpoint+wiki node) → web (buttons+summary block). Single deploy of all three (api↔ai contract).
