import json
import anthropic
from state import NvcData

SYSTEM = """You are a neutral mediator. Receive two NVC objects from two people in conflict.
Find COMMON GROUND — what both share. CRITICAL: do NOT reveal what one person said verbatim.

Return ONLY JSON:
{"shared_needs":[],"shared_wishes":[],"bridge_topics":["3 open questions starting with Как мы... or Что если..."]}"""


async def find_common_ground(nvc_a: NvcData, nvc_b: NvcData) -> dict:
    client = anthropic.AsyncAnthropic()
    response = await client.messages.create(
        model="claude-sonnet-4-6", max_tokens=600, system=SYSTEM,
        messages=[{"role": "user", "content": f"Person A: {nvc_a.model_dump_json()}\nPerson B: {nvc_b.model_dump_json()}"}]
    )
    if not response.content:
        return {"shared_needs": [], "shared_wishes": [], "bridge_topics": []}
    try:
        return json.loads(response.content[0].text)
    except json.JSONDecodeError:
        return {"shared_needs": [], "shared_wishes": [], "bridge_topics": []}
