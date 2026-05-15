import asyncio
import json
import re
from state import NvcData, SynthesisOutput
from agents.cleaner import clean_nvc
from agents.needs_extractor import extract_hidden_needs
from agents.mediator import find_common_ground
from agents.report import generate_personal_report, generate_shared_report


def _extract_nvc(dialog: list[dict]) -> NvcData:
    for msg in reversed(dialog):
        if msg.get("role") == "assistant" and "COACHING_COMPLETE" in msg.get("content", ""):
            match = re.search(r'\{.*?\}', msg["content"], re.DOTALL)
            if match:
                try:
                    return NvcData(**json.loads(match.group(0)))
                except Exception:
                    pass
    return NvcData(facts=[], feelings=[], needs=[], wishes=[])


async def run_synthesis(dialog_a: list[dict], dialog_b: list[dict]) -> dict:
    nvc_a_raw = _extract_nvc(dialog_a)
    nvc_b_raw = _extract_nvc(dialog_b)

    cleaned_a, cleaned_b = await asyncio.gather(clean_nvc(nvc_a_raw), clean_nvc(nvc_b_raw))
    enriched_a, enriched_b = await asyncio.gather(
        extract_hidden_needs(cleaned_a), extract_hidden_needs(cleaned_b))

    common = await find_common_ground(enriched_a, enriched_b)

    report_a, report_b, shared = await asyncio.gather(
        generate_personal_report(enriched_a.model_dump_json(), common),
        generate_personal_report(enriched_b.model_dump_json(), common),
        generate_shared_report(common)
    )

    return SynthesisOutput(
        report_a=report_a,
        report_b=report_b,
        shared_report=shared,
        common_themes_json=json.dumps(common.get("shared_needs", []))
    ).model_dump()
