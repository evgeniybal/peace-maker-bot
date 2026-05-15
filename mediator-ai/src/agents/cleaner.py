import json
import anthropic
from state import NvcData

SYSTEM = """Receive an NVC data object. Rewrite any accusatory or aggressive language into neutral statements.
"You always ignore me" → "There is a pattern where the person feels unseen"
Return ONLY valid JSON: {"facts":[],"feelings":[],"needs":[],"wishes":[],"hidden_needs":[]}"""


async def clean_nvc(nvc: NvcData) -> NvcData:
    client = anthropic.AsyncAnthropic()
    response = await client.messages.create(
        model="claude-sonnet-4-6", max_tokens=800, system=SYSTEM,
        messages=[{"role": "user", "content": nvc.model_dump_json()}]
    )
    if not response.content:
        return nvc
    try:
        return NvcData(**json.loads(response.content[0].text))
    except (json.JSONDecodeError, Exception):
        return nvc
