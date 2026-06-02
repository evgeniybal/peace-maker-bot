import json
from llm import get_client, MODEL, TEMPERATURE
from state import NvcData
from log import get_logger

log = get_logger("cleaner")

SYSTEM = """Receive an NVC data object. Rewrite any accusatory or aggressive language into neutral statements.
"You always ignore me" → "There is a pattern where the person feels unseen"
Return ONLY valid JSON: {"facts":[],"feelings":[],"needs":[],"wishes":[],"hidden_needs":[]}"""


async def clean_nvc(nvc: NvcData) -> NvcData:
    client = get_client()
    response = await client.chat.completions.create(
        model=MODEL, max_tokens=4000, temperature=TEMPERATURE,
        messages=[{"role": "system", "content": SYSTEM}, {"role": "user", "content": nvc.model_dump_json()}]
    )
    if not response.choices:
        log.warning("clean_nvc: no choices — returning input unchanged")
        return nvc
    content = response.choices[0].message.content
    try:
        return NvcData(**json.loads(content))
    except Exception as e:
        log.warning("clean_nvc: parse failed (%s) — returning input unchanged. raw=%r",
                    type(e).__name__, (content or "")[:300])
        return nvc
