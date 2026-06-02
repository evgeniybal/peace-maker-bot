import json
import re
from llm import get_client, MODEL, TEMPERATURE
from state import NvcData
from log import get_logger

log = get_logger("nvc_extractor")

SYSTEM = """Ты анализируешь диалог между AI-коучем и человеком, разбирающим конфликт с партнёром.
По ответам человека извлеки данные Ненасильственного Общения (НО):
- facts: что произошло, без оценок и осуждений
- feelings: какие чувства человек испытывал
- needs: какие глубинные потребности были затронуты
- wishes: что человек хотел(а) бы изменить

Опирайся ТОЛЬКО на то, что сказал человек (реплики «Человек:»). Отвечай на языке диалога.
Верни ТОЛЬКО валидный JSON без пояснений:
{"facts":[],"feelings":[],"needs":[],"wishes":[]}"""

_EMPTY = NvcData(facts=[], feelings=[], needs=[], wishes=[])


def _format_dialog(dialog: list[dict]) -> str:
    lines = []
    for msg in dialog:
        content = (msg.get("content") or "").strip()
        if not content:
            continue
        who = "Человек" if msg.get("role") == "user" else "Коуч"
        lines.append(f"{who}: {content}")
    return "\n".join(lines)


def _parse(text: str) -> NvcData:
    match = re.search(r"\{.*\}", text, re.DOTALL)
    if not match:
        log.warning("nvc_extractor: no JSON object in response: %r", text[:300])
        return _EMPTY
    try:
        return NvcData(**json.loads(match.group(0)))
    except Exception as e:
        log.warning("nvc_extractor: parse failed (%s): %r", type(e).__name__, text[:300])
        return _EMPTY


async def extract_nvc_from_dialog(dialog: list[dict]) -> NvcData:
    """Derive NVC data from a full coaching transcript.

    The coach emits a COACHING_COMPLETE {json} sentinel, but it is stripped
    before the dialog is persisted, so synthesis can't rely on finding it.
    This re-extracts the structured NVC data directly from the conversation.
    """
    transcript = _format_dialog(dialog)
    if not transcript:
        log.warning("nvc_extractor: empty transcript (dialog=%d msgs)", len(dialog))
        return _EMPTY
    client = get_client()
    response = await client.chat.completions.create(
        model=MODEL, max_tokens=800, temperature=TEMPERATURE,
        messages=[
            {"role": "system", "content": SYSTEM},
            {"role": "user", "content": transcript},
        ],
    )
    if not response.choices:
        log.warning("nvc_extractor: no choices in response")
        return _EMPTY
    return _parse(response.choices[0].message.content or "")
