import asyncio
import json
from llm import get_client, MODEL, TEMPERATURE
from log import get_logger

log = get_logger("report")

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
        role = m.get("role", "")
        content = m.get("content") or m.get("reasoning_content") or ""
        if role == "user" and content:
            lines.append(f"Человек: {content}")
        elif role == "assistant" and content and "COACHING_COMPLETE" not in content:
            lines.append(f"Коуч: {content}")
    return "\n".join(lines)


async def generate_personal_report(nvc_json: str, common_ground: dict, dialog: list[dict] | None = None,
                                   self_name: str = "", partner_name: str = "") -> str:
    dialog = dialog or []
    client = get_client()
    dialog_text = _format_dialog(dialog)
    names_note = ""
    if self_name or partner_name:
        names_note = (
            f"Этого человека зовут {self_name or 'участник'}; обращайся к нему на «ты». "
            f"Партнёра зовут {partner_name or 'партнёр'} — если упоминаешь партнёра, "
            f"называй его «{partner_name or 'партнёр'}» и НИКОГДА не выдумывай других имён. "
            f"АТРИБУЦИЯ (критически важно): не приписывай {self_name or 'этому человеку'} "
            f"чувства, слова или поступки партнёра, и наоборот — каждое наблюдение должно "
            f"относиться к тому, кто его действительно высказал в разговоре ниже.\n\n"
        )
    user_content = (
        f"{names_note}"
        f"Разговор с коучем:\n{dialog_text}\n\n"
        f"NVC: {nvc_json}\n"
        f"Общее: {json.dumps(common_ground, ensure_ascii=False)}"
    )
    for attempt in range(1, 4):
        try:
            response = await asyncio.wait_for(
                client.chat.completions.create(
                    model=MODEL, max_tokens=6000, temperature=TEMPERATURE,
                    messages=[
                        {"role": "system", "content": PERSONAL_SYS},
                        {"role": "user", "content": user_content},
                    ]
                ), timeout=180)
            if response.choices:
                msg = response.choices[0].message
                text = msg.content or getattr(msg, "reasoning_content", None) or ""
                if text:
                    return text
                log.warning("personal_report attempt %d: empty content", attempt)
        except asyncio.TimeoutError:
            log.warning("personal_report attempt %d: timed out after 180s", attempt)
            continue
        except Exception as e:
            log.warning("personal_report attempt %d: %s: %s", attempt, type(e).__name__, e)
            continue
    log.error("personal_report: all 3 attempts failed — returning empty")
    return ""


async def generate_shared_report(common_ground: dict, name_a: str = "", name_b: str = "") -> str:
    client = get_client()
    names_note = ""
    if name_a or name_b:
        names_note = (
            f"Участников зовут {name_a or 'один'} и {name_b or 'другой'}. Предпочитай «вы оба». "
            f"Если называешь кого-то лично — только этими именами; НИКОГДА не выдумывай других имён. "
            f"АТРИБУЦИЯ (критически важно): приписывая чувство или позицию конкретному человеку, "
            f"убедись, что это сказал именно он — не перепутай {name_a or 'одного'} и {name_b or 'другого'}.\n\n"
        )
    for attempt in range(1, 4):
        try:
            response = await asyncio.wait_for(
                client.chat.completions.create(
                    model=MODEL, max_tokens=6000, temperature=TEMPERATURE,
                    messages=[
                        {"role": "system", "content": SHARED_SYS},
                        {"role": "user", "content": names_note + json.dumps(common_ground, ensure_ascii=False)},
                    ]
                ), timeout=180)
            if response.choices:
                msg = response.choices[0].message
                text = msg.content or getattr(msg, "reasoning_content", None) or ""
                if text:
                    return text
                log.warning("shared_report attempt %d: empty content", attempt)
        except asyncio.TimeoutError:
            log.warning("shared_report attempt %d: timed out after 180s", attempt)
            continue
        except Exception as e:
            log.warning("shared_report attempt %d: %s: %s", attempt, type(e).__name__, e)
            continue
    log.error("shared_report: all 3 attempts failed — returning empty")
    return ""
