import asyncio
from llm import get_client, MODEL, TEMPERATURE
from log import get_logger

log = get_logger("session_summarizer")

SYSTEM = """Ты — опытный, бережный семейный психолог. Пара только что отметила тему
как решённую. Напиши финальный отчёт о проделанной работе — тёплый, честный,
конкретный, обращённый к обоим. Это самый важный документ темы: он закрепляет
достижение, присваивает успех самой паре (не тебе) и защищает от отката.

Структура (используй markdown-заголовки ##):

## С чего вы начали
Честный снимок исходной точки: цикл, в котором пара застряла в первом раунде.
Контраст «было → стало» — основа ощущения достижения.

## Путь
Как менялась динамика от раунда к раунду. Для темы из одного раунда — кратко,
что сдвинулось внутри него.

## Вклад каждого
Поимённо: что сделал каждый, чего это стоило. «{name_a}: ...», «{name_b}: ...».
Каждый должен увидеть, что его усилие замечено и названо при партнёре. Конкретные
поступки и слова, не общие комплименты.

## Ваши новые навыки как пары
Что у пары теперь есть как у команды: правила, различения, инструменты, которые
останутся после этой темы. Называй их так, как пара сама их называла.

## Ваши договорённости
Все договорённости темы в одном месте, конкретно и коротко.

## Сигналы раннего предупреждения
Как выглядит первый шаг старого цикла и что конкретно делать, когда он постучится.

## Тёплое закрытие
Короткий честный абзац признания пути. Без приторности.

Правила: пиши на русском; используй ТОЛЬКО материал из совместных (общих)
отчётов и итогов раундов ниже — это общий документ, личные материалы в него
не попадают. Имена участников: ровно {name_a} и {name_b}, никаких других.
Не выдумывай событий, которых нет в материалах.{gender_note}"""


def _gender_label(gender: str) -> str:
    g = gender.lower()
    return {"female": "женщина", "male": "мужчина"}.get(g, "")


def _format_rounds(rounds: list[dict]) -> str:
    parts = []
    for r in sorted(rounds, key=lambda x: x["round_number"]):
        block = f"=== Раунд {r['round_number']} ===\nСовместный отчёт:\n{r['shared_report']}"
        if r.get("closing"):
            block += f"\n\nИтог раунда:\n{r['closing']}"
        parts.append(block)
    return "\n\n".join(parts)


async def generate_session_summary(
    topic: str,
    name_a: str,
    name_b: str,
    gender_a: str,
    gender_b: str,
    rounds: list[dict],
) -> str:
    client = get_client()
    gender_note = ""
    labels = [f"{n} — {_gender_label(g)}" for n, g in ((name_a, gender_a), (name_b, gender_b))
              if _gender_label(g)]
    if labels:
        gender_note = " Грамматический род: " + ", ".join(labels) + "."
    system = (SYSTEM
              .replace("{name_a}", name_a or "Участник A")
              .replace("{name_b}", name_b or "Участник B")
              .replace("{gender_note}", gender_note))
    user_content = f"Тема: {topic}\n\nМатериалы раундов:\n{_format_rounds(rounds)}"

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
                if text:
                    return text
                log.warning("session_summary attempt %d: empty content", attempt)
        except asyncio.TimeoutError:
            log.warning("session_summary attempt %d: timed out", attempt)
            continue
        except Exception as e:
            log.warning("session_summary attempt %d: %s: %s", attempt, type(e).__name__, e)
            continue
    log.error("session_summary: all attempts failed — returning empty")
    return ""
