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


def _has_data(nvc: NvcData) -> bool:
    return any([nvc.facts, nvc.feelings, nvc.needs])


def _parse(text: str) -> NvcData:
    match = re.search(r"\{.*\}", text, re.DOTALL)
    if not match:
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

    Retries on empty/unparseable output: thinking models (deepseek-v4-*) can
    spend the whole token budget on reasoning and return empty content, which
    must not silently sink the entire synthesis.
    """
    transcript = _format_dialog(dialog)
    if not transcript:
        log.warning("nvc_extractor: empty transcript (dialog=%d msgs)", len(dialog))
        return _EMPTY
    client = get_client()
    for attempt in range(1, 4):
        # First try is deterministic; on retry, nudge temperature so a repeated
        # call can produce a different (non-empty) result instead of the same one.
        temperature = TEMPERATURE if attempt == 1 else 0.4
        try:
            response = await client.chat.completions.create(
                model=MODEL, max_tokens=2000, temperature=temperature,
                messages=[
                    {"role": "system", "content": SYSTEM},
                    {"role": "user", "content": transcript},
                ],
            )
        except Exception as e:
            log.warning("nvc_extractor attempt %d: request failed (%s): %s",
                        attempt, type(e).__name__, e)
            continue
        if not response.choices:
            log.warning("nvc_extractor attempt %d: no choices", attempt)
            continue
        msg = response.choices[0].message
        finish = response.choices[0].finish_reason
        # Prefer content; fall back to reasoning_content (thinking models sometimes
        # only populate the latter, but it can still contain the JSON object).
        text = msg.content or getattr(msg, "reasoning_content", None) or ""
        nvc = _parse(text)
        if _has_data(nvc):
            return nvc
        log.warning("nvc_extractor attempt %d: empty/unparseable "
                    "(finish=%s, content_len=%d, reasoning_len=%d)",
                    attempt, finish, len(msg.content or ""),
                    len(getattr(msg, "reasoning_content", None) or ""))
    log.error("nvc_extractor: all 3 attempts failed — returning empty")
    return _EMPTY
