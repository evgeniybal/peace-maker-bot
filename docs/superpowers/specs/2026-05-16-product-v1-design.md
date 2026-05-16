# AI Mediator — Product v1 Design Spec

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task.

**Goal:** Make the AI Mediator genuinely useful for two people in conflict — honest, personal, and completable end-to-end without confusion.

**Approach:** Three targeted improvements — AI report quality, honest coaching behavior, and session journey UX. No new architecture. No scope expansion.

**Language:** Russian (primary). All user-facing strings, AI prompts, and reports are in Russian.

---

## Context: what exists today

The core loop is working:
- Person A gets a private token URL → coached by AI using NVC (Facts → Feelings → Needs → Wishes)
- Person B does the same independently
- When both mark ready, synthesis runs → each gets a private personal report and a shared document

**Three known weaknesses this spec addresses:**

1. Reports are generic — the report LLM only sees extracted NVC fields, never the actual conversation
2. The coach never challenges — if someone only blames the other person, the coach keeps validating
3. The session journey has gaps — no onboarding, no partner link sharing UI, no post-report guidance

---

## Design area 1 — AI report quality

### Problem

The synthesis pipeline extracts structured NVC data from the coaching dialog (`facts`, `feelings`, `needs`, `wishes`) and passes only that JSON to the report LLM. The raw coaching conversation is discarded. The report LLM has no access to the person's actual words, what they returned to multiple times, or how they described the other person.

Result: reports that sound like they were written for a generic NVC user, not for this specific person in this specific conflict.

### Change: pass full dialog to report LLM

`generate_personal_report(nvc_json, common_ground)` becomes `generate_personal_report(nvc_json, common_ground, dialog)`.

The full coaching dialog is passed as additional context. The prompt instructs the LLM to reference specific things the person said — their actual words and phrases — not just the extracted categories.

### Personal report structure (two sections)

**Section 1 — What we heard from you**

2–3 paragraphs. Warm, second person (Ты...). Specific and personal — references actual phrases and moments from the coaching conversation. The person should read this and think "yes, that is exactly me and this specific situation" not "this could apply to anyone."

What to cover:
- What mattered most to them (what they returned to multiple times)
- How they experienced the other person's actions (not a judgment — a reflection)
- The underlying need beneath what they asked for on the surface

**Section 2 — One honest reflection**

1 short paragraph. The thing the coach noticed that the person may not want to hear. Framed as a question or gentle observation, never a verdict.

Examples of what this might surface:
- A pattern of interpreting the other person's actions as intentional when they may not be
- A demand framed as a need ("I want them to change X") with no acknowledgment of their own role
- A recurring theme the person kept returning to that suggests something deeper than the stated conflict

If the person was already genuinely self-aware and acknowledged their own part during coaching, this section acknowledges that instead: *"You showed real honesty about your own role in this — that is rare and will make the shared conversation more productive."*

This section is the core product differentiator. It is what separates the mediator from a regular AI chat that just validates.

### Shared report structure (three sections)

**Section 1 — What you both care about**

Specific overlapping needs and wishes drawn from both coaching sessions. Named precisely — not "you both need connection" but "you both mentioned wanting to feel like the relationship is a priority."

**Section 2 — Where you see it differently**

One honest sentence naming the real gap. Neutral, no blame. Example: *"One of you experienced the same event as a sign of disrespect; the other experienced it as a normal part of their life that did not require explanation."*

**Section 3 — Three conversation starters**

Specific to this conflict. Not generic NVC questions. Each starter should be something a real person could say to open the conversation — not a therapy prompt.

### Report length

- Personal report: 300–450 words total (currently capped at 800 tokens which produces truncated output)
- Shared report: 400–500 words total (currently capped at 1000 tokens)

Increase `max_tokens` to 1200 (personal) and 1500 (shared) to eliminate truncation.

---

## Design area 2 — Honest coaching behavior

### Problem

The coach follows NVC structure correctly but never challenges the person. If someone spends multiple turns describing only what the other person did wrong, the coach continues asking "how did that make you feel?" — which produces more blame with NVC vocabulary layered on top.

### Change: one redirecting question when blind spots are detected

**Trigger condition:** the person has responded 2 or more times with content that describes only the other person's actions or faults, with no self-reflection or acknowledgment of their own role.

**Coach response (once only):**

> *«Ты много рассказал(а) о том, что сделал(а) [другой человек]. Прежде чем продолжим — есть ли что-то в твоей реакции, что ты бы сделал(а) по-другому?»*

This question is asked once. If the person deflects or says no, the coach accepts the answer and continues without pressing further. The personal report's honest reflection section is responsible for surfacing the pattern — not the coach.

The coach does not argue, lecture, or repeat the challenge.

### Change: acknowledge genuine self-awareness

If the person spontaneously acknowledges their own role or fault without being prompted, the coach names it:

> *«Я замечаю, что ты честно смотришь на свою роль в этом — это важно и сделает совместный анализ намного полезнее.»*

This reinforces the behavior that makes the synthesis valuable. It also makes the person feel seen for their honesty, not just for their pain.

### Implementation

Both changes are prompt modifications to `mediator-ai/src/agents/coach.py` system prompt only. No pipeline or API changes required.

---

## Design area 3 — Session journey

### Problem 1: no onboarding

A person arrives at the session URL and sees "Как тебя зовут?" with no context. They do not know what is about to happen, how long it takes, or what they will get at the end.

### Fix: one onboarding screen before name entry

Displayed once, before the name input. Four lines:

```
Это приватное пространство для разбора конфликта.

ИИ поговорит с каждым из вас отдельно, затем создаст
совместный анализ.

Твой разговор останется приватным — партнёр не увидит,
что ты написал(а).

Займёт около 10 минут.
```

One "Начать" button. No skip option — it is short enough that everyone reads it. After clicking, the name entry screen appears as today.

---

### Problem 2: no partner link visible in the app

Person 1 completes name entry and starts coaching. There is no way to share the partner link from inside the app. Person 1 has to copy the URL from the browser — most users will not do this.

### Fix: persistent partner link panel during coaching

After person 1 enters their name and the first coach message appears, a small panel is shown at the top of the chat screen:

```
Пригласи партнёра
[ссылка]  [Скопировать]
```

The link is the token B URL for this session. The copy button copies it to clipboard. The panel is always visible during the coaching session — it does not disappear after copying. It uses a subdued visual style so it does not compete with the coaching conversation.

**Implementation note:** the API currently returns `tokenA` and `tokenB` in `POST /api/sessions`. The web client already knows both tokens at session creation. The partner link is simply `window.location.origin + '/session/' + tokenB`.

---

### Problem 3: no guidance after reports

Both reports load and the session ends. There is no signal about what to do with the information.

### Fix: "what to do next" block below the shared report tab

Shown only when the shared report tab is active. One short block at the bottom of the report card:

```
Прочитайте этот документ вместе.
Выберите один вопрос для разговора — только один.
Не нужно решать всё за один раз.
```

Three sentences. No buttons, no actions. The conversation starters in the shared report are the actual content — this block just frames how to use them.

---

## What this spec does not include

- Multi-session support — deferred. Will be triggered by mutual post-session feedback once session 1 is proven. No design yet.
- English language support — deferred. Start Russian, expand once core product is validated.
- Authentication or accounts — not in scope. Token URL model stays.
- Email or notifications — not in scope.
- Any changes to the synthesis pipeline architecture — only prompt changes and passing the full dialog to the report LLM.

---

## Success criteria

A session is successful if:
1. Person reads their personal report and it references something specific they said — not generic NVC categories
2. The honest reflection section surfaces something the person did not fully see about their own position
3. Both people have a shared document with conversation starters specific enough to actually use
4. Person 1 was able to share the session with person 2 without leaving the app

---

## Files affected

| File | Change |
|------|--------|
| `mediator-ai/src/agents/coach.py` | Add blind-spot challenge and self-awareness acknowledgment to system prompt |
| `mediator-ai/src/agents/report.py` | Add `dialog` parameter; update prompts for personal and shared reports; increase max_tokens |
| `mediator-ai/src/pipeline.py` | Pass `dialog_a`/`dialog_b` through to `generate_personal_report` calls |
| `mediator-web/src/pages/CoachingChat.tsx` | Add onboarding screen (shown once before name entry); add partner link panel |
| `mediator-web/src/pages/Reports.tsx` | Add "what to do next" block below shared report tab |
| `mediator-web/src/api/client.ts` | Verify session creation response includes both tokens (already does) |
