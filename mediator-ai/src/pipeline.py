import asyncio
import json
import re
from state import NvcData, SynthesisOutput
from agents.cleaner import clean_nvc
from agents.needs_extractor import extract_hidden_needs
from agents.mediator import find_common_ground
from agents.report import generate_personal_report, generate_shared_report
from agents.nvc_extractor import extract_nvc_from_dialog


def _has_data(nvc: NvcData) -> bool:
    return any([nvc.facts, nvc.feelings, nvc.needs])


def _extract_nvc(dialog: list[dict]) -> NvcData:
    """Fast path: read a persisted COACHING_COMPLETE {json} sentinel if present."""
    for msg in reversed(dialog):
        if msg.get("role") == "assistant" and "COACHING_COMPLETE" in msg.get("content", ""):
            match = re.search(r'\{.*\}', msg["content"], re.DOTALL)
            if match:
                try:
                    return NvcData(**json.loads(match.group(0)))
                except Exception:
                    pass
    return NvcData(facts=[], feelings=[], needs=[], wishes=[])


def _validate_nvc(nvc: NvcData, label: str) -> None:
    if not _has_data(nvc):
        raise ValueError(f"{label} coaching data is empty — dialog has no extractable NVC content")


async def run_synthesis(dialog_a: list[dict], dialog_b: list[dict]) -> dict:
    nvc_a_raw = _extract_nvc(dialog_a)
    nvc_b_raw = _extract_nvc(dialog_b)
    # The COACHING_COMPLETE sentinel is stripped before the dialog is persisted,
    # so it's normally absent here. Fall back to re-extracting NVC from the full
    # transcript (which still contains everything the person actually said).
    if not _has_data(nvc_a_raw):
        nvc_a_raw = await extract_nvc_from_dialog(dialog_a)
    if not _has_data(nvc_b_raw):
        nvc_b_raw = await extract_nvc_from_dialog(dialog_b)
    _validate_nvc(nvc_a_raw, "Participant A")
    _validate_nvc(nvc_b_raw, "Participant B")

    cleaned_a, cleaned_b = await asyncio.gather(clean_nvc(nvc_a_raw), clean_nvc(nvc_b_raw))
    enriched_a, enriched_b = await asyncio.gather(
        extract_hidden_needs(cleaned_a), extract_hidden_needs(cleaned_b))

    common = await find_common_ground(enriched_a, enriched_b)

    report_a = await generate_personal_report(enriched_a.model_dump_json(), common, dialog_a)
    report_b = await generate_personal_report(enriched_b.model_dump_json(), common, dialog_b)
    shared = await generate_shared_report(common)

    return SynthesisOutput(
        report_a=report_a,
        report_b=report_b,
        shared_report=shared,
        common_themes_json=json.dumps(common.get("shared_needs", []))
    ).model_dump()
