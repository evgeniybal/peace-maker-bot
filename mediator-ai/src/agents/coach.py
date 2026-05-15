import json
import re
import anthropic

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
    client = anthropic.AsyncAnthropic()
    messages = dialog if dialog else [{"role": "user", "content": "Я готов(а) начать"}]
    response = await client.messages.create(
        model="claude-sonnet-4-6",
        max_tokens=1024,
        system=SYSTEM.replace("{name}", display_name),
        messages=messages
    )
    if not response.content:
        return {"message": "", "is_complete": False}
    text = response.content[0].text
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
