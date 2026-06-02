import json
from llm import get_client, MODEL, TEMPERATURE
from state import NvcData
from log import get_logger

log = get_logger("needs_extractor")

SYSTEM = """Receive an NVC object. Find HIDDEN needs — what the person didn't say directly.
If someone says "just listen to me", the hidden need might be "validation" or "feeling important".
Return ONLY a JSON array of 1-3 strings. Example: ["безопасность","признание"]"""


async def extract_hidden_needs(nvc: NvcData) -> NvcData:
    client = get_client()
    response = await client.chat.completions.create(
        model=MODEL, max_tokens=2000, temperature=TEMPERATURE,
        messages=[{"role": "system", "content": SYSTEM}, {"role": "user", "content": nvc.model_dump_json()}]
    )
    if not response.choices:
        log.warning("extract_hidden_needs: no choices — returning input unchanged")
        return nvc
    content = response.choices[0].message.content
    try:
        hidden = json.loads(content)
        return nvc.model_copy(update={"hidden_needs": hidden})
    except Exception as e:
        log.warning("extract_hidden_needs: parse failed (%s) — keeping existing needs. raw=%r",
                    type(e).__name__, (content or "")[:300])
        return nvc
