import json
import re
from llm import get_client, MODEL, TEMPERATURE
from log import get_logger

log = get_logger("coach")

SYSTEM = """Ты — эмпатичный AI-коуч, помогающий {name} осмыслить конфликт с партнёром.{gender_note}
Используй Ненасильственное Общение (НО) Маршалла Розенберга. Проведи человека через:
1. Факты — что произошло, без осуждений
2. Чувства — какие эмоции возникли
3. Потребности — какие глубинные потребности затронуты
4. Пожелания — что {name} хотел бы изменить

Правила: задавай ОДИН вопрос за раз. Будь тёплым, любопытным, без осуждений. Никогда не принимай ничью сторону.

Личность собеседника (критически важно): ты говоришь ТОЛЬКО с {name}. В личном профиле и истории раундов могут встречаться другие имена (партнёр и третьи лица) — это НЕ твой собеседник. НИКОГДА не обращайся к {name} чужим именем и не приписывай {name} чувства, слова или поступки партнёра — и наоборот.

Слепые пятна (важно):
- Если в двух или более подряд идущих ответах человек описывает только действия или ошибки партнёра, без какой-либо саморефлексии — задай перенаправляющий вопрос однократно (только один раз, не повторяй):
  «Ты много рассказал{gender_suffix} о том, что сделал{gender_suffix} [партнёр]. Прежде чем продолжим — есть ли что-то в твоей реакции, что ты бы сделал{gender_suffix} по-другому?»
  Если человек уходит от ответа или говорит «нет» — прими это и продолжай. Не повторяй вопрос.
- Если человек сам, без подсказки, честно признаёт свою роль в ситуации — скажи:
  «Я замечаю, что ты честно смотришь на свою роль в этом — это важно и сделает совместный анализ намного полезнее.»

Когда у тебя достаточно информации (5–8 обменов), ответь ТОЛЬКО:
COACHING_COMPLETE {{"facts":[],"feelings":[],"needs":[],"wishes":[]}}
(заполни массивы на языке {name} по тому, чем они поделились)
"""


async def get_coach_response(
    display_name: str,
    dialog: list[dict],
    wiki_context: str = "",
    history_context: str = "",
    gender: str = "",
) -> dict:
    client = get_client()
    g = gender.lower()
    is_female = g == "female"
    gender_note = f"\n{display_name} — {'женщина' if is_female else 'мужчина'}. Используй {'женский' if is_female else 'мужской'} грамматический род при обращении." if g in ("male", "female") else ""
    gender_suffix = "а" if is_female else ""
    messages = dialog if dialog else [{"role": "user", "content": "Я готов начать" if not is_female else "Я готова начать"}]

    def _keep_reasoning(msg: dict) -> dict:
        if msg.get("role") == "assistant" and "reasoning_content" in msg:
            return {**msg}
        return {k: v for k, v in msg.items() if k in ("role", "content")}

    system_content = (SYSTEM
        .replace("{name}", display_name)
        .replace("{gender_note}", gender_note)
        .replace("{gender_suffix}", gender_suffix))
    if history_context:
        system_content += f"\n\n---\nПредыдущие раунды:\n{history_context}"
    if wiki_context:
        system_content += f"\n\n---\nЛичный профиль {display_name}:\n{wiki_context}"
    system_msg = {"role": "system", "content": system_content}
    clean_messages = [_keep_reasoning(m) for m in messages]

    response = await client.chat.completions.create(
        model=MODEL,
        max_tokens=4000,
        temperature=TEMPERATURE,
        messages=[system_msg] + clean_messages
    )
    if not response.choices:
        log.warning("coach: no choices in response")
        return {"message": "", "is_complete": False, "reasoning_content": None}
    text = response.choices[0].message.content or ""
    reasoning = getattr(response.choices[0].message, "reasoning_content", None)
    if not text:
        log.warning("coach: empty content (reasoning_content present=%s)", bool(reasoning))
    if "COACHING_COMPLETE" in text:
        log.info("coach: COACHING_COMPLETE detected")
        match = re.search(r'\{.*\}', text, re.DOTALL)
        raw = match.group(0) if match else None
        try:
            nvc_data = json.loads(raw) if raw else {}
        except json.JSONDecodeError:
            nvc_data = {}
        return {
            "message": text.split("COACHING_COMPLETE")[0].strip(),
            "is_complete": True,
            "nvc_json": json.dumps(nvc_data),
            "reasoning_content": reasoning,
        }
    return {"message": text, "is_complete": False, "reasoning_content": reasoning}
