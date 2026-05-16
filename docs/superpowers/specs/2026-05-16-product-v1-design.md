# AI Mediator — Product v1 Design Spec

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task.

**Goal:** A complete, psychologically grounded conflict resolution flow — from private coaching to joint facilitated dialogue — that gives two people real understanding of each other and one concrete agreement to move forward.

**Language:** Russian (primary). All user-facing strings, AI prompts, and reports are in Russian.

---

## Full product flow

```
┌─────────────────────────────────────────────────────────────┐
│ 1. Onboarding screen (new)                                  │
│    Brief explanation of what is about to happen             │
└────────────────────┬────────────────────────────────────────┘
                     │
        ┌────────────┴────────────┐
        ▼                         ▼
┌───────────────┐         ┌───────────────┐
│ 2. Private    │         │ 2. Private    │
│ coaching (A)  │         │ coaching (B)  │
│ NVC: facts →  │         │ NVC: facts →  │
│ feelings →    │         │ feelings →    │
│ needs →       │         │ needs →       │
│ wishes        │         │ wishes        │
└───────┬───────┘         └───────┬───────┘
        │                         │
        ▼                         ▼
┌───────────────┐         ┌───────────────┐
│ 3. Personal   │         │ 3. Personal   │
│ report (A)    │         │ report (B)    │
│ private,      │         │ private,      │
│ honest        │         │ honest        │
└───────┬───────┘         └───────┬───────┘
        │                         │
        └────────────┬────────────┘
                     ▼
        ┌────────────────────────┐
        │ 4. Joint session (new) │
        │ A + B + AI mediator    │
        │ Synchronous            │
        └────────────┬───────────┘
                     ▼
        ┌────────────────────────┐
        │ 5. One agreement       │
        │ Written by A and B     │
        │ AI helps with wording  │
        └────────────────────────┘
```

The shared report (currently the final output) becomes the opening document of the joint session — the bridge between private coaching and live dialogue.

---

## Design area 1 — AI report quality

### Problem

The synthesis pipeline extracts NVC data as structured JSON and passes only that to the report LLM. The raw coaching conversation is discarded. The report LLM has no access to the person's actual words, what they returned to multiple times, or how they described the other person.

Result: reports that sound like they were written for a generic NVC user, not for this specific person in this specific conflict.

### Fix: pass full dialog to report LLM

`generate_personal_report(nvc_json, common_ground)` becomes `generate_personal_report(nvc_json, common_ground, dialog)`.

The full coaching dialog is passed as additional context. The prompt instructs the LLM to reference specific words and phrases the person used — not just the extracted categories.

### Personal report — two sections

**Section 1 — Что мы услышали от тебя**

2–3 paragraphs. Warm, second person (Ты...). Specific — references actual phrases and moments from the coaching conversation. The person reads this and thinks "yes, that is exactly me" not "this could apply to anyone."

Covers:
- What mattered most to them (what they returned to multiple times)
- How they experienced the other person's actions (reflection, not judgment)
- The underlying need beneath what they asked for on the surface

**Section 2 — Одна честная мысль**

1 short paragraph. The thing the coach noticed that the person may not want to hear. A question or gentle observation — never a verdict.

What this might surface:
- A pattern of interpreting the other person's actions as intentional when they may not be
- A demand framed as a need with no acknowledgment of their own role
- A recurring theme that suggests something deeper than the stated conflict

If the person was already self-aware and acknowledged their own part, this section acknowledges that instead: *«Ты честно посмотрел(а) на свою роль в этом — это редкость и сделает совместный разговор намного продуктивнее.»*

This section is the core product differentiator. It separates the mediator from a regular AI chat that only validates.

### Shared report — three sections

The shared report is no longer a standalone final output. It becomes the opening document of the joint session — both participants read it together as the first act of the joint chat.

**Section 1 — Что важно для вас обоих**

Specific overlapping needs from both coaching sessions. Named precisely: not "you both need connection" but "вы оба упоминали, что хотите чувствовать себя приоритетом в этих отношениях."

**Section 2 — Где вы видите это по-разному**

One honest sentence naming the real gap. Neutral, no blame. Example: *«Один из вас воспринял это событие как знак неуважения; другой — как обычную часть своей жизни, которая не требует объяснений.»*

**Section 3 — Три вопроса для разговора**

Specific to this conflict. Not generic NVC prompts. These become the AI mediator's opening material in the joint session.

### Report length

- Personal report: target 300–450 words. Increase `max_tokens` to 1200.
- Shared report: target 400–500 words. Increase `max_tokens` to 1500.

---

## Design area 2 — Honest coaching behavior

### Problem

The coach follows NVC structure correctly but never challenges. If someone spends multiple turns describing only what the other person did wrong, the coach keeps asking "how did that make you feel?" — producing more blame with NVC vocabulary layered on top.

### Change: one redirecting question when blind spots are detected

**Trigger:** the person has responded 2 or more consecutive turns describing only the other person's actions or faults, with no self-reflection.

**Coach response (once only):**

> *«Ты много рассказал(а) о том, что сделал(а) [другой человек]. Прежде чем продолжим — есть ли что-то в твоей реакции, что ты бы сделал(а) по-другому?»*

Asked once. If the person deflects or says no, the coach accepts and continues. The personal report's honest reflection section handles the pattern — the coach does not repeat the challenge.

### Change: acknowledge genuine self-awareness

If the person spontaneously acknowledges their own role without being prompted:

> *«Я замечаю, что ты честно смотришь на свою роль в этом — это важно и сделает совместный анализ намного полезнее.»*

### Implementation

Both changes are system prompt modifications to `mediator-ai/src/agents/coach.py` only. No pipeline or API changes.

---

## Design area 3 — Session journey (UX)

### Fix 1: onboarding screen before name entry

Four lines, one "Начать" button:

```
Это приватное пространство для разбора конфликта.

ИИ поговорит с каждым из вас отдельно, затем вы встретитесь
в совместной сессии с ИИ-модератором.

Твой разговор останется приватным — партнёр не увидит,
что ты написал(а).

Займёт около 15–20 минут.
```

### Fix 2: partner link panel during coaching

After name entry, a persistent subdued panel at the top of the chat:

```
Пригласи партнёра
https://app.com/session/TOKEN_B    [Скопировать]
```

Always visible during coaching. Does not disappear after copying. Uses the `tokenB` already returned by `POST /api/sessions`.

### Fix 3: post-report entry point into joint session

After reading their personal report, each person sees a button:

```
[Перейти к совместной сессии →]
```

The button is active but shows a waiting state until both participants enter:

```
Ждём партнёра...  ● Ты готов(а)  ○ Партнёр ещё читает
```

When both have entered, the joint chat opens automatically.

---

## Design area 4 — Joint session (new)

This is the core new feature. It is a synchronous three-party chat: Person A, Person B, and the AI mediator. The AI has read both private coaching dialogs but never quotes them directly — it uses that knowledge to guide the conversation.

### Three phases

**Phase 1 — Opening and structure (5 min)**

The AI mediator opens with the shared report — reads out the 2-3 key points that both participants agreed on and the one key difference. Then asks each person to make one statement to the other — what they most want the other person to understand. A speaks, then B. No interruptions — the AI enforces turns:

> *«[Имя], это твоё время. Скажи одну вещь, которую ты больше всего хочешь, чтобы партнёр понял.»*

After each statement the AI reflects back briefly: *«Я слышу, что для тебя важно...»*

**Phase 2 — Free dialogue with AI moderation (10 min)**

Both can write freely. The AI monitors and intervenes when:

- One person starts blaming instead of expressing ("ты всегда...", "ты никогда...") → AI redirects: *«Попробуй сформулировать это как то, что ты чувствуешь, а не то, что он/она делает.»*
- The conversation goes in circles (same point made 3+ times) → AI names the loop and refocuses: *«Вы оба возвращаетесь к этому моменту. Похоже, за ним стоит что-то важное — что именно?»*
- Something critical from one person's private session is being missed → AI surfaces it indirectly, without revealing its source: *«Мне интересно — [имя], ты говорил(а) раньше о том, как важно чувствовать себя услышанным. Как ты чувствуешь себя в этом разговоре прямо сейчас?»*
- A moment of genuine connection or understanding occurs → AI names it: *«Это важный момент. Вы оба только что сказали очень похожую вещь.»*

The AI does not take sides, does not agree with either person's position, and does not judge.

**Phase 3 — Agreement (5 min)**

When the dialogue reaches a natural pause or after 10 minutes, the AI moves to closure:

> *«Вы хорошо поговорили. Давайте попробуем завершить одной конкретной договорённостью — одна вещь, которую каждый из вас готов сделать по-другому. Что это могло бы быть?»*

Both participants write their proposed agreement in the chat. The AI helps refine the language to make it concrete and mutual:

- Vague: *«Я буду стараться лучше общаться»*
- Concrete: *«Я буду предупреждать заранее, если планирую встречу с друзьями»*

The agreement is stored and becomes the final output of the session.

**Fallback if no agreement reached:**

If after two attempts they cannot agree on a formulation, the AI drafts a proposal based on what it heard:

> *«Вы пока не нашли общую формулировку — это нормально. Вот что я услышал от вас обоих. Вы не обязаны с этим соглашаться, но можете взять как отправную точку:»*
>
> *[Черновик договорённости]*

They can accept, edit, or reject it.

### Session state additions

New session status: `JointSession` — set when first participant enters the joint chat.

Existing statuses: `Waiting` → `Synthesizing` → `Complete` → `JointSession` → `Complete`

The session returns to `Complete` when the agreement is saved.

### New data: agreement

Stored alongside the shared report. Contains:
- Agreement text (as written by participants, possibly refined by AI)
- Type: `agreed` (mutual) or `proposed` (AI draft, not fully accepted)
- Timestamp

Accessible via the same token URL for 30 days.

### AI mediator agent

New agent: `mediator-ai/src/agents/joint_mediator.py`

The agent receives:
- Both full coaching dialogs (context only — never quoted)
- The shared report
- The live joint chat history (updated on each turn)

It decides on each turn whether to respond or stay silent. It responds only when:
- It is its turn in Phase 1 (structured opening)
- It detects one of the moderation triggers in Phase 2
- It is time to move to Phase 3
- A question is directed at it

It stays silent when the dialogue is productive and moving forward on its own.

### Real-time infrastructure

The joint chat uses the existing SignalR infrastructure (`SessionHub`). New events:

| Event | Direction | Meaning |
|-------|-----------|---------|
| `JoinJointSession` | client → server | Participant enters the joint chat |
| `JointSessionReady` | server → clients | Both participants present, chat opens |
| `JointMessage` | bidirectional | A message from participant or AI |
| `AgreementReached` | server → clients | Agreement saved, session complete |

New API endpoints:

| Endpoint | Method | Purpose |
|----------|--------|---------|
| `/api/joint/{token}/enter` | POST | Participant signals they are ready for joint session |
| `/api/joint/{token}/message` | POST | Send a message in the joint chat |
| `/api/joint/{token}/agreement` | POST | Save the final agreement |
| `/api/reports/{token}/agreement` | GET | Retrieve the agreement |

---

## What this spec does not include

- English language — deferred. Start Russian, prove the product, then expand.
- Authentication or accounts — not in scope. Token URL model stays.
- Email or notifications — not in scope.
- Group mediation (3+ people) — not in scope.
- Observer or therapist role — not in scope.
- Multi-session — triggered by mutual post-session feedback. No design yet.

---

## Success criteria

A session is successful if:
1. Person reads their personal report and it references something specific they said
2. The honest reflection section surfaces something they had not fully seen about their own position
3. Both people complete the joint session together
4. They leave with one concrete, specific agreement — not a vague intention
5. Person 1 was able to share the session with person 2 without leaving the app

---

## Files affected

### Existing files — modified

| File | Change |
|------|--------|
| `mediator-ai/src/agents/coach.py` | Add blind-spot challenge and self-awareness acknowledgment to system prompt |
| `mediator-ai/src/agents/report.py` | Add `dialog` parameter; update prompts; increase max_tokens |
| `mediator-ai/src/pipeline.py` | Pass full dialogs to `generate_personal_report` |
| `mediator-api/src/Mediator.Api/Models/Session.cs` | Add `JointSession` to `SessionStatus` enum |
| `mediator-api/src/Mediator.Api/Models/` | Add `Agreement` entity |
| `mediator-api/src/Mediator.Api/Services/ISessionService.cs` | Add joint session methods |
| `mediator-api/src/Mediator.Api/Services/SessionService.cs` | Implement joint session methods |
| `mediator-api/src/Mediator.Api/Hubs/SessionHub.cs` | Add `JoinJointSession`, `JointMessage`, `AgreementReached` events |
| `mediator-web/src/pages/CoachingChat.tsx` | Add onboarding screen; add partner link panel |
| `mediator-web/src/pages/Reports.tsx` | Add "enter joint session" button; waiting state |
| `mediator-web/src/api/client.ts` | Add joint session API calls |

### New files — created

| File | Purpose |
|------|---------|
| `mediator-ai/src/agents/joint_mediator.py` | AI mediator agent for joint session |
| `mediator-api/src/Mediator.Api/Controllers/JointController.cs` | Joint session endpoints |
| `mediator-api/src/Mediator.Api/Migrations/` | Migration for Agreement entity |
| `mediator-web/src/pages/JointChat.tsx` | Joint chat UI |
