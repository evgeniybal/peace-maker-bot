# AI Improvements — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Improve coaching quality and report personalization by adding blind-spot detection to the coach, restructuring personal and shared report prompts into named sections, and passing the full coaching dialog to the report LLM.

**Architecture:** All changes are in `mediator-ai` (Python). No API or database changes. `pipeline.py` passes raw dialogs down to `report.py`; `report.py` gains a new `dialog` parameter and new two-section (personal) and three-section (shared) prompts. `coach.py` gains blind-spot detection and self-awareness acknowledgment instructions in its system prompt.

**Tech Stack:** Python 3.12, FastAPI, AsyncOpenAI (DeepSeek), pytest, pytest-asyncio

---

## File map

| File | Change |
|------|--------|
| `mediator-ai/src/agents/coach.py` | Replace `SYSTEM` constant with Russian prompt that adds blind-spot detection and self-awareness acknowledgment rules |
| `mediator-ai/src/agents/report.py` | Replace `PERSONAL_SYS` + `SHARED_SYS`; add `dialog` param to `generate_personal_report`; bump max_tokens (personal 800→1200, shared 1000→1500) |
| `mediator-ai/src/pipeline.py` | Pass `dialog_a` / `dialog_b` to `generate_personal_report` |
| `mediator-ai/tests/test_coach_prompt.py` | **New** — verify blind-spot and self-awareness phrases in prompt; verify response shape |
| `mediator-ai/tests/test_report.py` | Update existing callers of `generate_personal_report` (add `[]` as third arg); add new tests for dialog inclusion, max_tokens, section headers |

---

### Task 1: Coach prompt — blind-spot detection + self-awareness acknowledgment

The coach currently has no instruction to challenge a person who only blames their partner. The spec requires one redirecting question (asked once) after 2+ consecutive blame-only turns, and warm acknowledgment if the person spontaneously owns their part.

**Files:**
- Modify: `mediator-ai/src/agents/coach.py`
- Create: `mediator-ai/tests/test_coach_prompt.py`

- [ ] **Step 1: Write failing tests**

Create `mediator-ai/tests/test_coach_prompt.py`:

```python
import pytest
from unittest.mock import AsyncMock, MagicMock, patch
from agents.coach import SYSTEM, get_coach_response


def test_system_prompt_has_blindspot_trigger():
    assert "двух или более" in SYSTEM or "2 или более" in SYSTEM or "два или более" in SYSTEM


def test_system_prompt_has_redirecting_question():
    assert "Ты много рассказал" in SYSTEM


def test_system_prompt_asks_blindspot_only_once():
    assert "однократно" in SYSTEM or "один раз" in SYSTEM or "только один" in SYSTEM


def test_system_prompt_has_self_awareness_acknowledgment():
    assert "честно смотришь на свою роль" in SYSTEM


@pytest.mark.asyncio
async def test_get_coach_response_returns_expected_shape():
    resp = MagicMock()
    resp.choices = [MagicMock()]
    resp.choices[0].message.content = "Расскажи, что произошло?"
    resp.choices[0].message.reasoning_content = None

    with patch("agents.coach.get_client", return_value=MagicMock(
        chat=MagicMock(completions=MagicMock(create=AsyncMock(return_value=resp)))
    )):
        result = await get_coach_response("Анна", [])

    assert "message" in result
    assert "is_complete" in result
    assert result["is_complete"] is False
```

- [ ] **Step 2: Run tests to verify they fail**

```bash
cd mediator-ai
python -m pytest tests/test_coach_prompt.py -v
```

Expected: `FAILED` — 4 of 5 tests fail because the SYSTEM prompt doesn't have the blind-spot instructions yet. The shape test may pass.

- [ ] **Step 3: Update the SYSTEM prompt in `mediator-ai/src/agents/coach.py`**

Replace the `SYSTEM` constant (the entire string, lines 5–16) with:

```python
SYSTEM = """Ты — эмпатичный AI-коуч, помогающий {name} осмыслить конфликт с партнёром.
Используй Ненасильственное Общение (НО) Маршалла Розенберга. Проведи человека через:
1. Факты — что произошло, без осуждений
2. Чувства — какие эмоции возникли
3. Потребности — какие глубинные потребности затронуты
4. Пожелания — что он/она хотел(а) бы изменить

Правила: задавай ОДИН вопрос за раз. Будь тёплым, любопытным, без осуждений. Никогда не принимай ничью сторону.

Слепые пятна (важно):
- Если в двух или более подряд идущих ответах человек описывает только действия или ошибки партнёра, без какой-либо саморефлексии — задай перенаправляющий вопрос однократно (только один раз, не повторяй):
  «Ты много рассказал(а) о том, что сделал(а) [партнёр]. Прежде чем продолжим — есть ли что-то в твоей реакции, что ты бы сделал(а) по-другому?»
  Если человек уходит от ответа или говорит «нет» — прими это и продолжай. Не повторяй вопрос.
- Если человек сам(а), без подсказки, честно признаёт свою роль в ситуации — скажи:
  «Я замечаю, что ты честно смотришь на свою роль в этом — это важно и сделает совместный анализ намного полезнее.»

Когда у тебя достаточно информации (5–8 обменов), ответь ТОЛЬКО:
COACHING_COMPLETE {{"facts":[],"feelings":[],"needs":[],"wishes":[]}}
(заполни массивы на языке {name} по тому, чем они поделились)
"""
```

- [ ] **Step 4: Run tests to verify they pass**

```bash
cd mediator-ai
python -m pytest tests/test_coach_prompt.py -v
```

Expected: `5 passed`.

- [ ] **Step 5: Run the full test suite to check for regressions**

```bash
cd mediator-ai
python -m pytest -v
```

Expected: all existing tests still pass (the coach change only affects the SYSTEM constant, nothing else).

- [ ] **Step 6: Commit**

```bash
git add mediator-ai/src/agents/coach.py mediator-ai/tests/test_coach_prompt.py
git commit -m "feat: add blind-spot challenge and self-awareness acknowledgment to coach prompt"
```

---

### Task 2: Report quality — dialog context, two-section personal prompt, three-section shared prompt

The report LLM currently receives only extracted NVC JSON and common ground — it never sees the actual words the person used. The spec requires passing the full dialog so the report can reference specific phrases and moments.

**Files:**
- Modify: `mediator-ai/src/agents/report.py`
- Modify: `mediator-ai/src/pipeline.py`
- Modify: `mediator-ai/tests/test_report.py`

- [ ] **Step 1: Write failing tests**

Add the following tests to `mediator-ai/tests/test_report.py`. The first three new tests will fail because `generate_personal_report` doesn't accept `dialog` yet:

```python
# Add these imports at the top of the existing test_report.py (they're already there, no change needed)
# Add these new test functions at the bottom of the file:

DIALOG = [
    {"role": "assistant", "content": "Расскажи, что произошло?"},
    {"role": "user", "content": "Он не пришёл на нашу встречу"},
    {"role": "assistant", "content": "COACHING_COMPLETE {\"facts\":[],\"feelings\":[],\"needs\":[],\"wishes\":[]}"},
]


@pytest.mark.asyncio
async def test_personal_report_includes_dialog_text_in_llm_call():
    """Dialog content must appear in the user message sent to the LLM."""
    captured = []

    async def capture(**kwargs):
        captured.append(kwargs["messages"])
        resp = MagicMock()
        resp.choices = [MagicMock(message=MagicMock(content="Отчёт", reasoning_content=None))]
        return resp

    client = MagicMock()
    client.chat.completions.create = capture
    with patch("agents.report.get_client", return_value=client):
        await generate_personal_report(NVC_JSON, COMMON, DIALOG)

    user_msg = next(m["content"] for m in captured[0] if m["role"] == "user")
    assert "Он не пришёл на нашу встречу" in user_msg


@pytest.mark.asyncio
async def test_personal_report_excludes_coaching_complete_from_dialog():
    """COACHING_COMPLETE lines must not appear in the dialog context sent to LLM."""
    captured = []

    async def capture(**kwargs):
        captured.append(kwargs["messages"])
        resp = MagicMock()
        resp.choices = [MagicMock(message=MagicMock(content="Отчёт", reasoning_content=None))]
        return resp

    client = MagicMock()
    client.chat.completions.create = capture
    with patch("agents.report.get_client", return_value=client):
        await generate_personal_report(NVC_JSON, COMMON, DIALOG)

    user_msg = next(m["content"] for m in captured[0] if m["role"] == "user")
    assert "COACHING_COMPLETE" not in user_msg


@pytest.mark.asyncio
async def test_personal_report_max_tokens_is_1200():
    captured = []

    async def capture(**kwargs):
        captured.append(kwargs)
        resp = MagicMock()
        resp.choices = [MagicMock(message=MagicMock(content="Отчёт", reasoning_content=None))]
        return resp

    client = MagicMock()
    client.chat.completions.create = capture
    with patch("agents.report.get_client", return_value=client):
        await generate_personal_report(NVC_JSON, COMMON, [])

    assert captured[0]["max_tokens"] == 1200


@pytest.mark.asyncio
async def test_shared_report_max_tokens_is_1500():
    captured = []

    async def capture(**kwargs):
        captured.append(kwargs)
        resp = MagicMock()
        resp.choices = [MagicMock(message=MagicMock(content="Общий", reasoning_content=None))]
        return resp

    client = MagicMock()
    client.chat.completions.create = capture
    with patch("agents.report.get_client", return_value=client):
        await generate_shared_report(COMMON)

    assert captured[0]["max_tokens"] == 1500


def test_personal_sys_has_two_named_sections():
    from agents.report import PERSONAL_SYS
    assert "Раздел 1" in PERSONAL_SYS
    assert "Раздел 2" in PERSONAL_SYS
    assert "честная мысль" in PERSONAL_SYS or "Одна честная" in PERSONAL_SYS


def test_shared_sys_has_three_named_sections():
    from agents.report import SHARED_SYS
    assert "Раздел 1" in SHARED_SYS
    assert "Раздел 2" in SHARED_SYS
    assert "Раздел 3" in SHARED_SYS
    assert "вопроса для разговора" in SHARED_SYS or "Три вопроса" in SHARED_SYS
```

Also update the two existing tests that call `generate_personal_report` with 2 args — add `[]` as the third argument:

```python
# Line ~21: change to:
async def test_personal_report_returns_text():
    with patch("agents.report.get_client", return_value=_mock_client("Личный отчёт")):
        result = await generate_personal_report(NVC_JSON, COMMON, [])
    assert result == "Личный отчёт"

# Line ~34: change to:
async def test_personal_report_falls_back_to_reasoning_content():
    resp = MagicMock()
    resp.choices = [MagicMock(message=MagicMock(content=None, reasoning_content="Из размышлений"))]
    client = MagicMock()
    client.chat.completions.create = AsyncMock(return_value=resp)
    with patch("agents.report.get_client", return_value=client):
        result = await generate_personal_report(NVC_JSON, COMMON, [])
    assert result == "Из размышлений"

# Line ~43: change to:
async def test_personal_report_retries_on_timeout():
    call_count = 0

    async def flaky_create(**kwargs):
        nonlocal call_count
        call_count += 1
        if call_count < 3:
            raise asyncio.TimeoutError()
        resp = MagicMock()
        resp.choices = [MagicMock(message=MagicMock(content="Успех", reasoning_content=None))]
        return resp

    client = MagicMock()
    client.chat.completions.create = flaky_create
    with patch("agents.report.get_client", return_value=client):
        result = await generate_personal_report(NVC_JSON, COMMON, [])
    assert result == "Успех"
    assert call_count == 3

# Line ~58: change to:
async def test_personal_report_returns_empty_after_all_timeouts():
    client = MagicMock()
    client.chat.completions.create = AsyncMock(side_effect=asyncio.TimeoutError())
    with patch("agents.report.get_client", return_value=client):
        result = await generate_personal_report(NVC_JSON, COMMON, [])
    assert result == ""

# test_common_ground_serialized_as_json_not_repr: update the assertion — the user message
# format changed so "Common:" no longer exists as a separator. Check the whole user message:
async def test_common_ground_serialized_as_json_not_repr():
    captured_content = []

    async def capture(**kwargs):
        msg = kwargs["messages"][-1]["content"]
        captured_content.append(msg)
        resp = MagicMock()
        resp.choices = [MagicMock(message=MagicMock(content="ok", reasoning_content=None))]
        return resp

    client = MagicMock()
    client.chat.completions.create = capture
    common = {"shared_needs": ["близость"]}
    with patch("agents.report.get_client", return_value=client):
        await generate_personal_report(NVC_JSON, common, [])
    assert '"shared_needs"' in captured_content[0]   # JSON double-quoted keys
    assert "{'shared_needs'" not in captured_content[0]  # no Python repr single-quotes
```

- [ ] **Step 2: Run tests to verify new tests fail**

```bash
cd mediator-ai
python -m pytest tests/test_report.py -v 2>&1 | head -40
```

Expected: new tests fail with `TypeError: generate_personal_report() takes 2 positional arguments but 3 were given` or similar. The existing tests also fail because 2-arg calls are now 3-arg.

- [ ] **Step 3: Rewrite `mediator-ai/src/agents/report.py`**

Replace the entire file with:

```python
import asyncio
import json
from llm import get_client, MODEL, TEMPERATURE

PERSONAL_SYS = """Ты — AI-медиатор. Напиши персональный инсайт для человека, опираясь на его реальный разговор с коучем (ниже) и извлечённые NVC-данные.

## Раздел 1 — Что мы услышали от тебя
2–3 абзаца. Тёплый тон, второе лицо (Ты...). Ссылайся на конкретные слова и моменты из разговора — человек должен подумать «да, это именно я», а не «это подходит всем».
Раскрой:
- что было самым важным (к чему он/она возвращался/ась несколько раз)
- как он/она воспринял(а) действия партнёра (отражение, без осуждения)
- глубокую потребность за поверхностным запросом

## Раздел 2 — Одна честная мысль
1 короткий абзац. Одно наблюдение, которое человек, возможно, не хочет слышать — вопрос или мягкое замечание, не вердикт.
Может выявить: паттерн интерпретации действий партнёра как намеренных; требование, сформулированное как потребность, без признания своей роли; повторяющуюся тему, указывающую на что-то глубже.
Если человек уже был честен и признал свою роль — напиши вместо этого: «Ты честно посмотрел(а) на свою роль в этом — это редкость и сделает совместный разговор намного продуктивнее.»

Пиши на русском. Длина: 300–450 слов."""

SHARED_SYS = """Ты — AI-медиатор. Напиши общий документ для двух людей на основе анализа медиации.

## Раздел 1 — Что важно для вас обоих
Конкретные совпадающие потребности из обоих разговоров. Называй точно: не «вы оба нуждаетесь в связи», а «вы оба упоминали, что хотите чувствовать себя приоритетом в этих отношениях».

## Раздел 2 — Где вы видите это по-разному
Одно честное предложение, называющее реальный разрыв. Нейтрально, без обвинений. Например: «Один из вас воспринял это событие как знак неуважения; другой — как обычную часть своей жизни, которая не требует объяснений.»

## Раздел 3 — Три вопроса для разговора
Три конкретных вопроса, специфичных для этого конфликта. Не общие NVC-подсказки. Они станут открывающим материалом для AI-модератора в совместной сессии.

КРИТИЧЕСКИ ВАЖНО: Не цитируй ни одного из участников напрямую. Используй «вы оба», «есть общая потребность в». Пиши на русском. Длина: 400–500 слов."""


def _format_dialog(dialog: list[dict]) -> str:
    lines = []
    for m in dialog:
        role, content = m.get("role", ""), m.get("content", "")
        if role == "user":
            lines.append(f"Человек: {content}")
        elif role == "assistant" and "COACHING_COMPLETE" not in content:
            lines.append(f"Коуч: {content}")
    return "\n".join(lines)


async def generate_personal_report(nvc_json: str, common_ground: dict, dialog: list[dict] = []) -> str:
    client = get_client()
    dialog_text = _format_dialog(dialog)
    user_content = (
        f"Разговор с коучем:\n{dialog_text}\n\n"
        f"NVC: {nvc_json}\n"
        f"Общее: {json.dumps(common_ground, ensure_ascii=False)}"
    )
    for _ in range(3):
        try:
            response = await asyncio.wait_for(
                client.chat.completions.create(
                    model=MODEL, max_tokens=1200, temperature=TEMPERATURE,
                    messages=[
                        {"role": "system", "content": PERSONAL_SYS},
                        {"role": "user", "content": user_content},
                    ]
                ), timeout=90)
            if response.choices:
                msg = response.choices[0].message
                text = msg.content or getattr(msg, "reasoning_content", None) or ""
                if text:
                    return text
        except asyncio.TimeoutError:
            continue
    return ""


async def generate_shared_report(common_ground: dict) -> str:
    client = get_client()
    for _ in range(3):
        try:
            response = await asyncio.wait_for(
                client.chat.completions.create(
                    model=MODEL, max_tokens=1500, temperature=TEMPERATURE,
                    messages=[
                        {"role": "system", "content": SHARED_SYS},
                        {"role": "user", "content": json.dumps(common_ground, ensure_ascii=False)},
                    ]
                ), timeout=90)
            if response.choices:
                msg = response.choices[0].message
                text = msg.content or getattr(msg, "reasoning_content", None) or ""
                if text:
                    return text
        except asyncio.TimeoutError:
            continue
    return ""
```

- [ ] **Step 4: Update `mediator-ai/src/pipeline.py`** — pass dialogs to `generate_personal_report`

In `run_synthesis`, change lines 40–41:

```python
# Before:
report_a = await generate_personal_report(enriched_a.model_dump_json(), common)
report_b = await generate_personal_report(enriched_b.model_dump_json(), common)

# After:
report_a = await generate_personal_report(enriched_a.model_dump_json(), common, dialog_a)
report_b = await generate_personal_report(enriched_b.model_dump_json(), common, dialog_b)
```

- [ ] **Step 5: Run all tests to verify**

```bash
cd mediator-ai
python -m pytest -v
```

Expected: all tests pass, including the new ones. Count should increase by 6 (the new tests in test_report.py plus test_coach_prompt.py already done).

- [ ] **Step 6: Commit**

```bash
git add mediator-ai/src/agents/report.py mediator-ai/src/pipeline.py mediator-ai/tests/test_report.py
git commit -m "feat: report uses full coaching dialog; two-section personal prompt; three-section shared prompt"
```

---

## Self-review

**Spec coverage check:**

| Spec requirement | Task |
|-----------------|------|
| Coach: redirect after 2+ blame-only turns | Task 1 |
| Coach: acknowledge spontaneous self-awareness | Task 1 |
| Coach: redirect asked only once | Task 1 |
| Personal report: pass full dialog to LLM | Task 2 |
| Personal report: Section 1 "Что мы услышали от тебя" | Task 2 |
| Personal report: Section 2 "Одна честная мысль" | Task 2 |
| Personal report: max_tokens 1200 | Task 2 |
| Shared report: Section 1 (shared needs) | Task 2 |
| Shared report: Section 2 (real gap) | Task 2 |
| Shared report: Section 3 (3 questions for joint session) | Task 2 |
| Shared report: max_tokens 1500 | Task 2 |

All requirements covered. No gaps.
