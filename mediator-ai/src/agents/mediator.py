import json
import re
from llm import get_client, MODEL, TEMPERATURE
from state import NvcData
from log import get_logger

log = get_logger("mediator")

SYSTEM = """You are a neutral mediator. Receive two NVC objects from two people in conflict.
Find COMMON GROUND — what both share. CRITICAL: do NOT reveal what one person said verbatim.

Return ONLY JSON:
{"shared_needs":[],"shared_wishes":[],"bridge_topics":["3 open questions starting with Как мы... or Что если..."]}"""

_EMPTY = {"shared_needs": [], "shared_wishes": [], "bridge_topics": []}


async def find_common_ground(nvc_a: NvcData, nvc_b: NvcData) -> dict:
    client = get_client()
    response = await client.chat.completions.create(
        model=MODEL, max_tokens=4000, temperature=TEMPERATURE,
        messages=[{"role": "system", "content": SYSTEM}, {"role": "user", "content": f"Person A: {nvc_a.model_dump_json()}\nPerson B: {nvc_b.model_dump_json()}"}]
    )
    if not response.choices:
        log.warning("find_common_ground: no choices in response")
        return dict(_EMPTY)
    content = response.choices[0].message.content
    if not content:
        log.warning("find_common_ground: empty content (reasoning_content=%s)",
                    bool(getattr(response.choices[0].message, "reasoning_content", None)))
        return dict(_EMPTY)
    try:
        return json.loads(content)
    except json.JSONDecodeError:
        # Models sometimes wrap JSON in prose/fences — try to salvage the object.
        match = re.search(r"\{.*\}", content, re.DOTALL)
        if match:
            try:
                return json.loads(match.group(0))
            except json.JSONDecodeError:
                pass
        log.warning("find_common_ground: non-JSON response: %r", content[:500])
        return dict(_EMPTY)
