import json
from llm import get_client, MODEL, TEMPERATURE
from state import NvcData

SYSTEM = """You are a neutral mediator. Receive two NVC objects from two people in conflict.
Find COMMON GROUND — what both share. CRITICAL: do NOT reveal what one person said verbatim.

Return ONLY JSON:
{"shared_needs":[],"shared_wishes":[],"bridge_topics":["3 open questions starting with Как мы... or Что если..."]}"""


async def find_common_ground(nvc_a: NvcData, nvc_b: NvcData) -> dict:
    client = get_client()
    response = await client.chat.completions.create(
        model=MODEL, max_tokens=600, temperature=TEMPERATURE,
        messages=[{"role": "system", "content": SYSTEM}, {"role": "user", "content": f"Person A: {nvc_a.model_dump_json()}\nPerson B: {nvc_b.model_dump_json()}"}]
    )
    if not response.choices:
        return {"shared_needs": [], "shared_wishes": [], "bridge_topics": []}
    try:
        return json.loads(response.choices[0].message.content)
    except json.JSONDecodeError:
        return {"shared_needs": [], "shared_wishes": [], "bridge_topics": []}
