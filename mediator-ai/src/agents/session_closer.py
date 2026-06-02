import asyncio
from llm import get_client, MODEL, TEMPERATURE
from log import get_logger

log = get_logger("session_closer")

SYSTEM = """Ты — AI-медиатор. Совместная сессия двух партнёров подходит к концу.
На основе общего документа и истории их живого разговора подведи практический итог.

Участников зовут {name_a} и {name_b}. Обращайся по именам. НИКОГДА не цитируй
приватные коучинг-разговоры дословно — обобщай.

Верни итог СТРОГО в таком формате (Markdown), на русском:

## Что вы поняли друг о друге
2–4 предложения. Симметрично, по именам, без обвинений. Назови ключевую потребность
каждого, которая прояснилась в разговоре.

## О чём вы договорились
Маленькие, конкретные, выполнимые действия — по одному на каждого. Симметрично
(оба что-то делают). Формулируй как поведение, не как абстракцию.
- **{name_a}:** <одно конкретное действие>
- **{name_b}:** <одно конкретное действие>
- **Вместе:** <опционально один общий пункт, если уместно>

## Следующий шаг
Одна тёплая фраза: предложи попробовать это в ближайшую неделю и вернуться к новой
сессии, если снова застрянут. Заверши на ноте связи, а не проблемы.

Если разговор не привёл к согласию — в разделе «О чём вы договорились» честно напиши,
что общей договорённости пока нет, но теперь каждый знает, что важно другому, и это
уже сближает. Не выдумывай обязательства, которых не было."""


async def generate_session_closing(
    dialog_a: list[dict],
    dialog_b: list[dict],
    shared_report: str,
    joint_history: list[dict],
    name_a: str = "",
    name_b: str = "",
) -> str:
    client = get_client()
    a = name_a or "Участник A"
    b = name_b or "Участник B"

    history_text = "\n".join(
        f"{m.get('name') or ('Модератор' if m.get('role') == 'mediator' else 'Участник')}: {m.get('content', '')}"
        for m in joint_history
    )
    system = SYSTEM.replace("{name_a}", a).replace("{name_b}", b)
    user_content = (
        f"Общий документ:\n{shared_report}\n\n"
        f"История совместного разговора:\n{history_text or '(разговор был коротким)'}"
    )

    for attempt in range(1, 4):
        try:
            response = await asyncio.wait_for(
                client.chat.completions.create(
                    model=MODEL, max_tokens=4000, temperature=TEMPERATURE,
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
