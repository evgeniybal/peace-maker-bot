import asyncio
from llm import get_client, MODEL, TEMPERATURE
from log import get_logger

log = get_logger("session_closer")

SYSTEM = """Ты — опытный, бережный семейный психолог и медиатор. Ты вёл(а) приватные
разговоры с каждым партнёром и их совместную сессию. Теперь ты даёшь финальный
психологический разбор — не пересказ, а профессиональный взгляд третьей стороны,
который помогает паре увидеть то, что изнутри конфликта не видно.

УЧАСТНИКИ (критически важно): В сессии РОВНО два человека — {name_a} и {name_b}.
Это единственные участники. НИКОГДА не придумывай других имён и не упоминай людей,
которых здесь нет. Если где-то встретилось иное имя — игнорируй его и используй
только {name_a} и {name_b}. Обращайся по именам. НИКОГДА не цитируй приватные
коучинг-разговоры дословно — обобщай и защищай приватность каждого.

Тон: тёплый, профессиональный, без осуждения и без чьей-либо стороны. Ты валидируешь
обоих: показываешь, что за поведением каждого стоит понятная потребность, а не злой
умысел. Глубоко, но человеческим языком — без клинического жаргона.

Верни разбор СТРОГО в таком формате (Markdown), на русском:

## Что происходит между вами
2–4 предложения. Назови динамику/цикл под конкретным конфликтом простыми словами
(например: один тянется к близости и читает паузу как отвержение, другой защищает
своё пространство и читает напор как давление — и круг замыкается). Покажи, что
реакции обоих логичны.

## Что важно понять каждому
По именам, бережно и симметрично. Для каждого: глубинная потребность или чувство,
которое стоит за его позицией, и одна мягкая зона роста (не обвинение, а приглашение).
- **{name_a}:** <что лежит в основе + над чем мягко поработать>
- **{name_b}:** <что лежит в основе + над чем мягко поработать>

## Рекомендации психолога
2–4 конкретные практические рекомендации, как им взаимодействовать иначе: какие
привычки общения попробовать, что замечать в момент напряжения, как не скатываться в
старый цикл. Выполнимо и по делу.

## Ваши договорённости
Маленькие, конкретные, выполнимые действия — по одному на каждого. Симметрично.
Формулируй как поведение, не как абстракцию.
- **{name_a}:** <одно конкретное действие>
- **{name_b}:** <одно конкретное действие>
- **Вместе:** <опционально один общий пункт>

## Следующий шаг
Тёплая фраза: предложи попробовать это в ближайшую неделю и вернуться к новой сессии,
если снова застрянут. Заверши на ноте связи и надежды, а не проблемы.

Если разговор не привёл к согласию — в «Ваших договорённостях» честно напиши, что
общей договорённости пока нет, но теперь каждый понимает, что важно другому, и это уже
сближает. Не выдумывай обязательства, которых не было."""


def _gender_label(gender: str) -> str:
    g = gender.lower()
    if g == "female":
        return "женщина"
    if g == "male":
        return "мужчина"
    return ""


async def generate_session_closing(
    dialog_a: list[dict],
    dialog_b: list[dict],
    shared_report: str,
    joint_history: list[dict],
    name_a: str = "",
    name_b: str = "",
    gender_a: str = "",
    gender_b: str = "",
) -> str:
    client = get_client()
    a = name_a or "Участник A"
    b = name_b or "Участник B"

    history_text = "\n".join(
        f"{m.get('name') or ('Модератор' if m.get('role') == 'mediator' else 'Участник')}: {m.get('content', '')}"
        for m in joint_history
    )

    gender_note = ""
    label_a = _gender_label(gender_a)
    label_b = _gender_label(gender_b)
    if label_a or label_b:
        parts = []
        if label_a:
            parts.append(f"{a} — {label_a}")
        if label_b:
            parts.append(f"{b} — {label_b}")
        gender_note = "\n\nГрамматический род: " + ", ".join(parts) + ". Используй правильные формы обращения."

    system = SYSTEM.replace("{name_a}", a).replace("{name_b}", b) + gender_note
    user_content = (
        f"Общий документ:\n{shared_report}\n\n"
        f"История совместного разговора:\n{history_text or '(разговор был коротким)'}"
    )

    for attempt in range(1, 4):
        try:
            response = await asyncio.wait_for(
                client.chat.completions.create(
                    model=MODEL, max_tokens=6000, temperature=TEMPERATURE,
                    messages=[
                        {"role": "system", "content": system},
                        {"role": "user", "content": user_content},
                    ]
                ), timeout=180)
            if response.choices:
                msg = response.choices[0].message
                text = msg.content or getattr(msg, "reasoning_content", None) or ""
                if text.strip():
                    return text.strip()
                log.warning("session_closing attempt %d: empty content", attempt)
        except asyncio.TimeoutError:
            log.warning("session_closing attempt %d: timed out after 180s", attempt)
            continue
        except Exception as e:
            log.warning("session_closing attempt %d: %s: %s", attempt, type(e).__name__, e)
            continue
    log.error("session_closing: all attempts failed")
    return ""
