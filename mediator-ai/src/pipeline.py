import asyncio
import json
import re
from state import NvcData, SynthesisOutput
from agents.cleaner import clean_nvc
from agents.needs_extractor import extract_hidden_needs
from agents.mediator import find_common_ground
from agents.report import generate_personal_report, generate_shared_report
from agents.nvc_extractor import extract_nvc_from_dialog
from log import get_logger

log = get_logger("pipeline")


def _nvc_summary(nvc: NvcData) -> str:
    return (f"facts={len(nvc.facts)} feelings={len(nvc.feelings)} "
            f"needs={len(nvc.needs)} wishes={len(nvc.wishes)} hidden={len(nvc.hidden_needs)}")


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
    log.info("=== synthesis START: A=%d msgs, B=%d msgs ===", len(dialog_a), len(dialog_b))

    # Step 1 — recover NVC data for both participants.
    nvc_a_raw = _extract_nvc(dialog_a)
    nvc_b_raw = _extract_nvc(dialog_b)
    log.info("step1 sentinel extract: A[%s] B[%s]", _nvc_summary(nvc_a_raw), _nvc_summary(nvc_b_raw))
    # The COACHING_COMPLETE sentinel is stripped before the dialog is persisted,
    # so it's normally absent here. Fall back to re-extracting NVC from the full
    # transcript (which still contains everything the person actually said).
    if not _has_data(nvc_a_raw):
        log.info("step1 A: no sentinel — extracting NVC from dialog via LLM")
        nvc_a_raw = await extract_nvc_from_dialog(dialog_a)
        log.info("step1 A extracted: %s", _nvc_summary(nvc_a_raw))
    if not _has_data(nvc_b_raw):
        log.info("step1 B: no sentinel — extracting NVC from dialog via LLM")
        nvc_b_raw = await extract_nvc_from_dialog(dialog_b)
        log.info("step1 B extracted: %s", _nvc_summary(nvc_b_raw))
    _validate_nvc(nvc_a_raw, "Participant A")
    _validate_nvc(nvc_b_raw, "Participant B")

    # Step 2 — neutralize accusatory language.
    log.info("step2 clean_nvc...")
    cleaned_a, cleaned_b = await asyncio.gather(clean_nvc(nvc_a_raw), clean_nvc(nvc_b_raw))
    log.info("step2 cleaned: A[%s] B[%s]", _nvc_summary(cleaned_a), _nvc_summary(cleaned_b))

    # Step 3 — surface hidden needs.
    log.info("step3 extract_hidden_needs...")
    enriched_a, enriched_b = await asyncio.gather(
        extract_hidden_needs(cleaned_a), extract_hidden_needs(cleaned_b))
    log.info("step3 enriched: A[%s] B[%s]", _nvc_summary(enriched_a), _nvc_summary(enriched_b))

    # Step 4 — find common ground.
    log.info("step4 find_common_ground...")
    common = await find_common_ground(enriched_a, enriched_b)
    log.info("step4 common ground: type=%s keys=%s",
             type(common).__name__, list(common.keys()) if isinstance(common, dict) else "N/A")

    # Step 5 — generate reports.
    log.info("step5 generate_personal_report A...")
    report_a = await generate_personal_report(enriched_a.model_dump_json(), common, dialog_a)
    log.info("step5 report A: %d chars", len(report_a or ""))
    log.info("step5 generate_personal_report B...")
    report_b = await generate_personal_report(enriched_b.model_dump_json(), common, dialog_b)
    log.info("step5 report B: %d chars", len(report_b or ""))
    log.info("step5 generate_shared_report...")
    shared = await generate_shared_report(common)
    log.info("step5 shared report: %d chars", len(shared or ""))

    if not report_a or not report_b or not shared:
        log.warning("one or more reports empty: A=%d B=%d shared=%d chars",
                    len(report_a or ""), len(report_b or ""), len(shared or ""))

    log.info("=== synthesis DONE ===")
    return SynthesisOutput(
        report_a=report_a,
        report_b=report_b,
        shared_report=shared,
        common_themes_json=json.dumps(common.get("shared_needs", []))
    ).model_dump()
