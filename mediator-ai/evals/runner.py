"""Async eval runner: real LLM calls against agents.wiki_linker, raw output
scored by evals.metrics. Never wired into CI — every run costs money.
"""
import asyncio
import json
import os
import sys
from dataclasses import dataclass
from datetime import date
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "src"))

from agents.wiki_linker import link_user_wiki, link_project_wiki  # noqa: E402
from wiki_writer import format_catalog  # noqa: E402

from evals import metrics  # noqa: E402
from evals.cases import Case, load_all  # noqa: E402

CASES_DIR = Path(__file__).parent / "wiki_linker" / "cases"
BASELINE_PATH = Path(__file__).parent / "wiki_linker" / "baseline.json"
TOLERANCE = 0.02
CONCURRENCY = 4

# Sentence ranges from the prompts: 3-6 (user persona), 3-5 (project round).
BODY_RANGE = {"user": (3, 6), "project": (3, 5)}


@dataclass
class CaseResult:
    case: Case
    score: float
    per_metric: dict[str, float]   # averaged over repeats
    spread: tuple[float, float]    # min/max run score


def score_run(case: Case, body: str, links: dict[str, list[str]]) -> dict[str, float]:
    """One run's scores. Parse failure zeroes everything — the other metrics
    are meaningless on a failed parse and must not inflate the average."""
    lo, hi = BODY_RANGE[case.mode]
    scores = {
        "parse_ok": metrics.parse_ok(body, links),
        "link_discipline": metrics.link_discipline(links, case.valid_targets),
        "body_russian": metrics.body_russian(body),
        "body_length": metrics.body_length(body, lo, hi),
        "attribution": metrics.attribution(body, case.forbidden_names),
    }
    if case.expected_links:
        scores["expected_coverage"] = metrics.expected_coverage(links, case.expected_links)
    if case.mode == "project":
        scores["round_is_hub"] = metrics.round_is_hub(links, case.round_filename)
    if scores["parse_ok"] == 0.0:
        return {k: 0.0 for k in scores}
    return scores


async def run_case(case: Case) -> CaseResult:
    run_scores: list[dict[str, float]] = []
    for _ in range(case.repeat):
        if case.mode == "user":
            body, links = await link_user_wiki(
                format_catalog(case.catalog), case.round_filenames)
        else:
            body, links = await link_project_wiki(
                format_catalog(case.catalog), case.round_number, case.round_filename)
        run_scores.append(score_run(case, body, links))

    keys = run_scores[0].keys()
    per_metric = {k: sum(s[k] for s in run_scores) / len(run_scores) for k in keys}
    totals = [sum(s.values()) / len(s) for s in run_scores]
    return CaseResult(
        case=case,
        score=sum(totals) / len(totals),
        per_metric=per_metric,
        spread=(min(totals), max(totals)),
    )


def compare_baseline(total: float, baseline_total: float | None) -> str:
    if baseline_total is None:
        return "no baseline — run with --update-baseline to set one"
    if total < baseline_total - TOLERANCE:
        return f"baseline: {baseline_total:.2f}   ⚠ REGRESSION {total - baseline_total:+.2f}"
    return f"baseline: {baseline_total:.2f}   ok"


async def run_all(only: list[str] | None = None) -> list[CaseResult]:
    cases = load_all(CASES_DIR)
    if only:
        cases = [c for c in cases if c.name in only]
        missing = set(only) - {c.name for c in cases}
        if missing:
            raise SystemExit(f"unknown cases: {', '.join(sorted(missing))}")
    sem = asyncio.Semaphore(CONCURRENCY)

    async def guarded(case: Case) -> CaseResult:
        async with sem:
            return await run_case(case)

    return list(await asyncio.gather(*(guarded(c) for c in cases)))


def main(argv: list[str]) -> int:
    if "wiki_linker" not in argv:
        print("usage: python -m evals wiki_linker [--cases name1,name2] [--update-baseline]")
        return 2
    if not os.environ.get("LLM_API_KEY"):
        print("LLM_API_KEY is not set — eval runs make real LLM calls.")
        return 2

    only = None
    if "--cases" in argv:
        only = argv[argv.index("--cases") + 1].split(",")

    results = asyncio.run(run_all(only))
    all_metrics = sorted({k for r in results for k in r.per_metric})

    header = f"{'case':<32} {'score':>5}  " + "  ".join(f"{m[:6]:>6}" for m in all_metrics)
    print(header)
    for r in results:
        cells = "  ".join(
            f"{r.per_metric[m]:>6.2f}" if m in r.per_metric else f"{'—':>6}"
            for m in all_metrics)
        spread = f"  (±{r.spread[1] - r.spread[0]:.2f})" if r.case.repeat > 1 else ""
        print(f"{r.case.name:<32} {r.score:>5.2f}  {cells}{spread}")

    total = sum(r.score for r in results) / len(results)
    baseline_total = None
    if BASELINE_PATH.exists():
        baseline_total = json.loads(BASELINE_PATH.read_text())["total"]
    verdict = compare_baseline(total, baseline_total)
    print(f"\nTOTAL: {total:.2f}   {verdict}")

    if "--update-baseline" in argv:
        BASELINE_PATH.write_text(json.dumps({
            "total": round(total, 4),
            "per_case": {r.case.name: round(r.score, 4) for r in results},
            "model": os.environ.get("LLM_MODEL", "deepseek-v4-pro"),
            "date": date.today().isoformat(),
        }, ensure_ascii=False, indent=2) + "\n")
        print(f"baseline updated: {BASELINE_PATH}")
        return 0

    return 1 if "REGRESSION" in verdict else 0
