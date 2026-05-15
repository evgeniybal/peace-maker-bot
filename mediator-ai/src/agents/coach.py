import json
import re
from llm import get_client, MODEL

SYSTEM = """You are a compassionate AI coach helping {name} reflect on a conflict with their partner.
Use Non-Violent Communication (NVC) by Marshall Rosenberg. Guide them through:
1. Facts — what happened, without judgment
2. Feelings — what emotions arose
3. Needs — what underlying needs were affected
4. Wishes — what they would like to happen

Rules: ask ONE question at a time. Be warm, curious, non-judgmental. Never take sides.
When you have enough (5-8 exchanges), respond ONLY with:
COACHING_COMPLETE {"facts":[],"feelings":[],"needs":[],"wishes":[]}
(fill arrays in {name}'s language based on what they shared)
"""


async def get_coach_response(display_name: str, dialog: list[dict]) -> dict:
    client = get_client()
    messages = dialog if dialog else [{"role": "user", "content": "Я готов(а) начать"}]
    response = await client.chat.completions.create(
        model=MODEL,
        max_tokens=1024,
        messages=[{"role": "system", "content": SYSTEM.replace("{name}", display_name)}] + messages
    )
    if not response.choices:
        return {"message": "", "is_complete": False}
    text = response.choices[0].message.content
    if "COACHING_COMPLETE" in text:
        match = re.search(r'\{.*\}', text, re.DOTALL)
        raw = match.group(0) if match else None
        try:
            nvc_data = json.loads(raw) if raw else {}
        except json.JSONDecodeError:
            nvc_data = {}
        return {
            "message": text.split("COACHING_COMPLETE")[0].strip(),
            "is_complete": True,
            "nvc_json": json.dumps(nvc_data)
        }
    return {"message": text, "is_complete": False}
