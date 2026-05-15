import json
from llm import get_client, MODEL, TEMPERATURE
from state import NvcData

SYSTEM = """Receive an NVC data object. Rewrite any accusatory or aggressive language into neutral statements.
"You always ignore me" → "There is a pattern where the person feels unseen"
Return ONLY valid JSON: {"facts":[],"feelings":[],"needs":[],"wishes":[],"hidden_needs":[]}"""


async def clean_nvc(nvc: NvcData) -> NvcData:
    client = get_client()
    response = await client.chat.completions.create(
        model=MODEL, max_tokens=800, temperature=TEMPERATURE,
        messages=[{"role": "system", "content": SYSTEM}, {"role": "user", "content": nvc.model_dump_json()}]
    )
    if not response.choices:
        return nvc
    try:
        return NvcData(**json.loads(response.choices[0].message.content))
    except (json.JSONDecodeError, Exception):
        return nvc
