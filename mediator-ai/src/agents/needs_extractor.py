import json
import anthropic
from state import NvcData

SYSTEM = """Receive an NVC object. Find HIDDEN needs — what the person didn't say directly.
If someone says "just listen to me", the hidden need might be "validation" or "feeling important".
Return ONLY a JSON array of 1-3 strings. Example: ["безопасность","признание"]"""


async def extract_hidden_needs(nvc: NvcData) -> NvcData:
    client = anthropic.AsyncAnthropic()
    response = await client.messages.create(
        model="claude-sonnet-4-6", max_tokens=200, system=SYSTEM,
        messages=[{"role": "user", "content": nvc.model_dump_json()}]
    )
    if not response.content:
        return nvc
    try:
        hidden = json.loads(response.content[0].text)
        return nvc.model_copy(update={"hidden_needs": hidden})
    except (json.JSONDecodeError, Exception):
        return nvc
