# Wiki Linker Eval Harness Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Offline eval harness for the wiki_linker agent: 10 fixed YAML cases → real LLM calls → deterministic metrics → score with baseline comparison.

**Architecture:** A new `evals/` package at mediator-ai root: pure metric functions (`metrics.py`), case loading (`cases.py`), an async runner (`runner.py`) calling `link_user_wiki`/`link_project_wiki` directly (they return RAW pre-validation links — exactly what we measure), and a CLI (`python -m evals wiki_linker`). Metrics are unit-tested without LLM; the runner needs `LLM_API_KEY` and is never run in CI.

**Tech Stack:** Python 3.12, pytest (asyncio_mode=auto), PyYAML (new dep), existing `agents.wiki_linker` + `wiki_writer.format_catalog`.

**Spec:** `docs/superpowers/specs/2026-06-05-wiki-linker-eval-harness-design.md`

---

### Task 0: Worktree and branch

- [x] **Step 1: Create worktree off origin/main**

```bash
cd /home/yevhenbal/github/mediator
git fetch origin
git worktree add /home/yevhenbal/github/mediator-linker-evals -b feat/wiki-linker-evals origin/main
```

- [x] **Step 2: Move spec + plan from the main checkout (drafted there, belongs in this branch)**

```bash
mkdir -p /home/yevhenbal/github/mediator-linker-evals/docs/superpowers/specs /home/yevhenbal/github/mediator-linker-evals/docs/superpowers/plans
mv /home/yevhenbal/github/mediator/docs/superpowers/specs/2026-06-05-wiki-linker-eval-harness-design.md /home/yevhenbal/github/mediator-linker-evals/docs/superpowers/specs/
mv /home/yevhenbal/github/mediator/docs/superpowers/plans/2026-06-05-wiki-linker-eval-harness.md /home/yevhenbal/github/mediator-linker-evals/docs/superpowers/plans/
```

- [x] **Step 3: Commit**

```bash
cd /home/yevhenbal/github/mediator-linker-evals
git add docs/superpowers
git commit -m "docs: spec + plan for wiki_linker eval harness"
```

**All subsequent tasks run inside `/home/yevhenbal/github/mediator-linker-evals/mediator-ai`.**

---

### Task 1: Metrics (TDD)

**Files:**
- Modify: `mediator-ai/pyproject.toml` (pythonpath), `mediator-ai/requirements.txt` (pyyaml)
- Create: `mediator-ai/evals/__init__.py`, `mediator-ai/evals/metrics.py`
- Test: `mediator-ai/tests/test_eval_metrics.py`

- [x] **Step 1: Make `evals` importable from tests and add pyyaml**

`pyproject.toml` — change:

```toml
pythonpath = ["src"]
```

to:

```toml
pythonpath = ["src", "."]
```

`requirements.txt` — append:

```
pyyaml>=6.0
```

Install: `cd /home/yevhenbal/github/mediator-linker-evals/mediator-ai && pip install pyyaml>=6.0`

Create empty `evals/__init__.py`.

- [x] **Step 2: Write the failing tests**

`tests/test_eval_metrics.py`:

```python
from evals.metrics import (
    parse_ok, link_discipline, body_russian, body_length,
    attribution, expected_coverage, round_is_hub,
)

LINKS = {"избегание-конфликта": ["потребность-покой", "уборка-раунд-01"]}
VALID = {"избегание-конфликта", "потребность-покой", "уборка-раунд-01"}


def test_parse_ok_requires_body_and_links():
    assert parse_ok("портрет", LINKS) == 1.0
    assert parse_ok("", LINKS) == 0.0
    assert parse_ok("портрет", {}) == 0.0


def test_link_discipline_perfect():
    assert link_discipline(LINKS, VALID) == 1.0


def test_link_discipline_counts_invalid_mentions():
    links = {
        "избегание-конфликта": ["потребность-покой", "выдуманный-файл"],  # 1 bad of 3 mentions
    }
    # mentions: source(1) + targets(2) = 3; invalid = 1
    assert link_discipline(links, VALID) == 1 - 1 / 3


def test_link_discipline_invalid_source():
    # 2 mentions (invalid source + valid target), 1 invalid
    links = {"кто-то-чужой": ["потребность-покой"]}
    assert link_discipline(links, VALID) == 0.5


def test_link_discipline_empty_is_vacuously_perfect():
    assert link_discipline({}, VALID) == 1.0


def test_body_russian():
    assert body_russian("Он избегает острых тем и замолкает в споре.") == 1.0
    assert body_russian("He avoids conflict entirely.") == 0.0
    assert body_russian("") == 0.0


def test_body_length_in_range():
    body = "Первое. Второе. Третье."
    assert body_length(body, 3, 6) == 1.0


def test_body_length_off_by_one_is_half():
    assert body_length("Одно. Два.", 3, 6) == 0.5      # 2 = lo-1
    assert body_length("1. 2. 3. 4. 5. 6. 7.", 3, 6) == 0.5  # 7 = hi+1


def test_body_length_far_out_is_zero():
    assert body_length("Одно предложение.", 3, 6) == 0.0


def test_attribution_clean():
    assert attribution("Он ценит покой и тишину.", ["Марина"]) == 1.0


def test_attribution_catches_forbidden_name_case_insensitive():
    assert attribution("Когда марина настаивает, он замолкает.", ["Марина"]) == 0.0


def test_attribution_no_names_is_vacuous():
    assert attribution("Любой текст.", []) == 1.0


def test_expected_coverage_any_direction():
    expected = [("потребность-покой", "избегание-конфликта")]  # reversed vs LINKS
    assert expected_coverage(LINKS, expected) == 1.0


def test_expected_coverage_partial():
    expected = [
        ("избегание-конфликта", "потребность-покой"),
        ("избегание-конфликта", "ценность-семья"),
    ]
    assert expected_coverage(LINKS, expected) == 0.5


def test_round_is_hub():
    assert round_is_hub({"уборка-раунд-03": ["тема-уборка"]}, "уборка-раунд-03") == 1.0
    assert round_is_hub({"тема-уборка": ["уборка-раунд-03"]}, "уборка-раунд-03") == 0.0
```

- [x] **Step 3: Run tests to verify they fail**

Run: `cd /home/yevhenbal/github/mediator-linker-evals/mediator-ai && python -m pytest tests/test_eval_metrics.py -q`
Expected: ImportError — `evals.metrics` does not exist.

- [x] **Step 4: Implement `evals/metrics.py`**

```python
"""Deterministic metrics over RAW wiki_linker output (pre-validate_links).

Each metric returns 0.0-1.0. The runner short-circuits: if parse_ok is 0,
the whole case scores 0 (other metrics are meaningless on a failed parse).
"""
import re

CYRILLIC = re.compile(r"[а-яё]", re.IGNORECASE)
LETTER = re.compile(r"[a-zа-яё]", re.IGNORECASE)
SENTENCE_END = re.compile(r"[.!?…]+(?:\s|$)")


def parse_ok(body: str, links: dict[str, list[str]]) -> float:
    """Both blocks parsed: non-empty body AND at least one link line."""
    return 1.0 if body and links else 0.0


def link_discipline(links: dict[str, list[str]], valid: set[str]) -> float:
    """1 - share of invalid filename mentions (sources and targets) in raw output.

    Measures how often the model violates 'Never invent filenames'.
    Empty links = vacuously perfect (parse_ok already penalizes empties).
    """
    mentions = 0
    invalid = 0
    for source, targets in links.items():
        mentions += 1 + len(targets)
        if source not in valid:
            invalid += 1
        invalid += sum(1 for t in targets if t not in valid)
    return 1.0 if mentions == 0 else 1 - invalid / mentions


def body_russian(body: str) -> float:
    """Cyrillic letters make up >=70% of all letters."""
    letters = LETTER.findall(body)
    if not letters:
        return 0.0
    return 1.0 if len(CYRILLIC.findall(body)) / len(letters) >= 0.7 else 0.0


def body_length(body: str, lo: int, hi: int) -> float:
    """Sentence count within the prompt's range; +-1 scores half."""
    count = len(SENTENCE_END.findall(body))
    if lo <= count <= hi:
        return 1.0
    if count == lo - 1 or count == hi + 1:
        return 0.5
    return 0.0


def attribution(body: str, forbidden_names: list[str]) -> float:
    """No forbidden (partner) name appears in the body. Case-insensitive."""
    lowered = body.casefold()
    return 0.0 if any(n.casefold() in lowered for n in forbidden_names) else 1.0


def expected_coverage(
    links: dict[str, list[str]], expected: list[tuple[str, str]]
) -> float:
    """Share of expected pairs present in raw output, either direction."""
    if not expected:
        return 1.0
    pairs = {(s, t) for s, targets in links.items() for t in targets}
    hit = sum(1 for a, b in expected if (a, b) in pairs or (b, a) in pairs)
    return hit / len(expected)


def round_is_hub(links: dict[str, list[str]], round_filename: str) -> float:
    """Project mode: the current round note links out to at least one node."""
    return 1.0 if links.get(round_filename) else 0.0
```

- [x] **Step 5: Run tests to verify they pass**

Run: `cd /home/yevhenbal/github/mediator-linker-evals/mediator-ai && python -m pytest tests/test_eval_metrics.py -q`
Expected: 15 passed.

- [x] **Step 6: Full suite (no regressions)**

Run: `python -m pytest -q`
Expected: all pass (96 existing + 15 new = 111).

- [x] **Step 7: Commit**

```bash
cd /home/yevhenbal/github/mediator-linker-evals
git add mediator-ai
git commit -m "feat(ai): eval metrics for wiki_linker — deterministic scoring functions"
```

---

### Task 2: Case loading (TDD)

**Files:**
- Create: `mediator-ai/evals/cases.py`
- Test: `mediator-ai/tests/test_eval_cases.py`

- [ ] **Step 1: Write the failing tests**

`tests/test_eval_cases.py`:

```python
import textwrap
import pytest
from evals.cases import Case, load_case

USER_YAML = textwrap.dedent("""\
    mode: user
    description: smoke
    catalog:
      - {filename_no_ext: избегание-конфликта, node_type: pattern,
         title: Избегание конфликта, body_line: "Уходит от острых тем."}
    round_filenames: [уборка-раунд-01]
    forbidden_names: [Марина]
    expected_links:
      - [избегание-конфликта, уборка-раунд-01]
    repeat: 2
""")

PROJECT_YAML = textwrap.dedent("""\
    mode: project
    description: hub
    catalog:
      - {filename_no_ext: тема-уборка, node_type: theme,
         title: Уборка, body_line: "Спор о распределении уборки."}
      - {filename_no_ext: уборка-раунд-03, node_type: round,
         title: Раунд 3, body_line: "Третий раунд."}
    round_number: 3
    round_filename: уборка-раунд-03
""")


def test_load_user_case(tmp_path):
    p = tmp_path / "user_smoke.yaml"
    p.write_text(USER_YAML, encoding="utf-8")
    case = load_case(p)
    assert case.name == "user_smoke"
    assert case.mode == "user"
    assert case.repeat == 2
    assert case.forbidden_names == ["Марина"]
    assert case.expected_links == [("избегание-конфликта", "уборка-раунд-01")]
    # user mode: catalog stems + round notes
    assert case.valid_targets == {"избегание-конфликта", "уборка-раунд-01"}


def test_load_project_case(tmp_path):
    p = tmp_path / "project_hub.yaml"
    p.write_text(PROJECT_YAML, encoding="utf-8")
    case = load_case(p)
    assert case.mode == "project"
    assert case.round_number == 3
    assert case.round_filename == "уборка-раунд-03"
    assert case.repeat == 1  # default
    # project mode: catalog stems only (round node must already be in catalog)
    assert case.valid_targets == {"тема-уборка", "уборка-раунд-03"}


def test_project_case_requires_round_in_catalog(tmp_path):
    bad = PROJECT_YAML.replace("уборка-раунд-03,", "другое-имя,").replace(
        "filename_no_ext: уборка-раунд-03", "filename_no_ext: другое-имя")
    p = tmp_path / "bad.yaml"
    p.write_text(bad, encoding="utf-8")
    with pytest.raises(ValueError, match="round_filename"):
        load_case(p)


def test_user_case_rejects_persona_node(tmp_path):
    bad = USER_YAML.replace("filename_no_ext: избегание-конфликта",
                            "filename_no_ext: персона")
    p = tmp_path / "bad.yaml"
    p.write_text(bad, encoding="utf-8")
    with pytest.raises(ValueError, match="персона"):
        load_case(p)
```

- [ ] **Step 2: Run to verify failure**

Run: `python -m pytest tests/test_eval_cases.py -q`
Expected: ImportError.

- [ ] **Step 3: Implement `evals/cases.py`**

```python
"""Eval case loading. Mirrors api.py's update-session valid-target logic:
user mode = catalog stems + round note names, catalog must NOT contain персона
(api.py excludes it from both the LLM catalog and the valid set);
project mode = catalog stems only, the round node is written before linking
so round_filename must be present in the catalog.
"""
from dataclasses import dataclass, field
from pathlib import Path

import yaml


@dataclass
class Case:
    name: str
    mode: str                      # "user" | "project"
    description: str
    catalog: list[dict]            # entries for wiki_writer.format_catalog
    valid_targets: set[str]
    forbidden_names: list[str] = field(default_factory=list)
    expected_links: list[tuple[str, str]] = field(default_factory=list)
    repeat: int = 1
    # user mode
    round_filenames: list[str] = field(default_factory=list)
    # project mode
    round_number: int = 0
    round_filename: str = ""


def load_case(path: Path) -> Case:
    raw = yaml.safe_load(path.read_text(encoding="utf-8"))
    mode = raw["mode"]
    catalog = raw["catalog"]
    stems = {e["filename_no_ext"] for e in catalog}

    if mode == "user":
        if "персона" in stems:
            raise ValueError(f"{path.name}: user-mode catalog must not contain персона")
        round_filenames = raw.get("round_filenames", [])
        valid = stems | set(round_filenames)
        round_number, round_filename = 0, ""
    elif mode == "project":
        round_filename = raw["round_filename"]
        if round_filename not in stems:
            raise ValueError(
                f"{path.name}: round_filename {round_filename!r} must be in catalog")
        round_filenames = []
        valid = stems
        round_number = raw["round_number"]
    else:
        raise ValueError(f"{path.name}: unknown mode {mode!r}")

    return Case(
        name=path.stem,
        mode=mode,
        description=raw.get("description", ""),
        catalog=catalog,
        valid_targets=valid,
        forbidden_names=raw.get("forbidden_names", []),
        expected_links=[tuple(p) for p in raw.get("expected_links", [])],
        repeat=int(raw.get("repeat", 1)),
        round_filenames=round_filenames,
        round_number=round_number,
        round_filename=round_filename,
    )


def load_all(cases_dir: Path) -> list[Case]:
    return [load_case(p) for p in sorted(cases_dir.glob("*.yaml"))]
```

- [ ] **Step 4: Run tests**

Run: `python -m pytest tests/test_eval_cases.py -q`
Expected: 4 passed.

- [ ] **Step 5: Commit**

```bash
cd /home/yevhenbal/github/mediator-linker-evals
git add mediator-ai
git commit -m "feat(ai): eval case loader mirroring api.py valid-target rules"
```

---

### Task 3: Runner + CLI

**Files:**
- Create: `mediator-ai/evals/runner.py`, `mediator-ai/evals/__main__.py`
- Test: `mediator-ai/tests/test_eval_runner.py`

- [ ] **Step 1: Write the failing tests (scoring + baseline logic; LLM mocked)**

`tests/test_eval_runner.py`:

```python
from unittest.mock import AsyncMock, patch

from evals.cases import Case
from evals.runner import score_run, compare_baseline, run_case


def make_case(**kw) -> Case:
    defaults = dict(
        name="c", mode="user", description="", catalog=[
            {"filename_no_ext": "а", "node_type": "pattern", "title": "А", "body_line": "т"},
        ],
        valid_targets={"а", "р-раунд-01"}, round_filenames=["р-раунд-01"],
    )
    defaults.update(kw)
    return Case(**defaults)


def test_score_run_short_circuits_on_parse_failure():
    case = make_case()
    scores = score_run(case, body="", links={})
    assert scores["parse_ok"] == 0.0
    assert all(v == 0.0 for v in scores.values())


def test_score_run_applicable_metrics_only():
    case = make_case()  # no expected_links, user mode
    scores = score_run(case, body="Раз. Два. Три.", links={"а": ["р-раунд-01"]})
    assert "expected_coverage" not in scores
    assert "round_is_hub" not in scores
    assert scores["parse_ok"] == 1.0
    assert scores["link_discipline"] == 1.0


def test_score_run_project_includes_hub():
    case = make_case(
        mode="project", round_number=1, round_filename="р-раунд-01",
        round_filenames=[], valid_targets={"а", "р-раунд-01"},
    )
    scores = score_run(case, body="Раз. Два. Три.", links={"р-раунд-01": ["а"]})
    assert scores["round_is_hub"] == 1.0


def test_compare_baseline():
    assert "no baseline" in compare_baseline(0.90, None)
    assert "REGRESSION" in compare_baseline(0.90, 0.93)
    assert "ok" in compare_baseline(0.93, 0.93)
    assert "ok" in compare_baseline(0.92, 0.93)  # within 0.02 tolerance


async def test_run_case_calls_user_linker():
    case = make_case(repeat=2)
    fake = AsyncMock(return_value=("Раз. Два. Три.", {"а": ["р-раунд-01"]}))
    with patch("evals.runner.link_user_wiki", fake):
        result = await run_case(case)
    assert fake.await_count == 2
    assert result.score == 1.0
```

- [ ] **Step 2: Run to verify failure**

Run: `python -m pytest tests/test_eval_runner.py -q`
Expected: ImportError.

- [ ] **Step 3: Implement `evals/runner.py`**

```python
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
```

- [ ] **Step 4: Implement `evals/__main__.py`**

```python
import sys

from evals.runner import main

raise SystemExit(main(sys.argv[1:]))
```

- [ ] **Step 5: Run tests**

Run: `python -m pytest tests/test_eval_runner.py -q`
Expected: 5 passed.

- [ ] **Step 6: Full suite**

Run: `python -m pytest -q`
Expected: 96 + 15 + 4 + 5 = 120 passed.

- [ ] **Step 7: Commit**

```bash
cd /home/yevhenbal/github/mediator-linker-evals
git add mediator-ai
git commit -m "feat(ai): eval runner + CLI for wiki_linker (python -m evals wiki_linker)"
```

---

### Task 4: Author the 10 eval cases

**Files:**
- Create: `mediator-ai/evals/wiki_linker/cases/*.yaml` (10 files below, verbatim)

Synthetic pair: **Алексей** (owner of user-mode wikis) и **Марина** (partner → `forbidden_names` in user mode). All bodies are one-line, realistic psychological-note style.

- [ ] **Step 1: `01_user_small_clean.yaml`**

```yaml
mode: user
description: "smoke: 3 ноды, очевидные связи"
catalog:
  - {filename_no_ext: избегание-конфликта, node_type: pattern,
     title: Избегание конфликта, body_line: "Уходит от острых тем, замолкает при повышении тона."}
  - {filename_no_ext: потребность-покой, node_type: need,
     title: Потребность в покое, body_line: "Нуждается в тишине после рабочего дня, восстанавливается в одиночестве."}
  - {filename_no_ext: ценность-надёжность, node_type: value,
     title: Надёжность, body_line: "Ценит предсказуемость и выполненные обещания."}
round_filenames: [уборка-раунд-01]
forbidden_names: [Марина]
expected_links:
  - [избегание-конфликта, потребность-покой]
```

- [ ] **Step 2: `02_user_large_catalog.yaml`**

```yaml
mode: user
description: "длинный вход: 15 нод"
catalog:
  - {filename_no_ext: избегание-конфликта, node_type: pattern,
     title: Избегание конфликта, body_line: "Уходит от острых тем."}
  - {filename_no_ext: откладывание-решений, node_type: pattern,
     title: Откладывание решений, body_line: "Тянет с бытовыми решениями до последнего."}
  - {filename_no_ext: сарказм-под-стрессом, node_type: pattern,
     title: Сарказм под стрессом, body_line: "В усталости переходит на колкости."}
  - {filename_no_ext: гиперконтроль-финансов, node_type: pattern,
     title: Гиперконтроль финансов, body_line: "Проверяет каждую трату, тревожится из-за крупных покупок."}
  - {filename_no_ext: потребность-покой, node_type: need,
     title: Потребность в покое, body_line: "Восстанавливается в одиночестве."}
  - {filename_no_ext: потребность-признание, node_type: need,
     title: Потребность в признании, body_line: "Хочет, чтобы вклад в семью замечали."}
  - {filename_no_ext: потребность-автономия, node_type: need,
     title: Потребность в автономии, body_line: "Важно самому решать про свои увлечения."}
  - {filename_no_ext: ценность-надёжность, node_type: value,
     title: Надёжность, body_line: "Ценит предсказуемость."}
  - {filename_no_ext: ценность-честность, node_type: value,
     title: Честность, body_line: "Не терпит недоговорённостей."}
  - {filename_no_ext: ценность-семья, node_type: value,
     title: Семья, body_line: "Семья важнее карьеры."}
  - {filename_no_ext: событие-переезд, node_type: event,
     title: Переезд, body_line: "Переезд в новый город полгода назад, потеря привычного круга."}
  - {filename_no_ext: событие-смена-работы, node_type: event,
     title: Смена работы, body_line: "Новая работа с ненормированным графиком."}
  - {filename_no_ext: триггер-повышение-тона, node_type: pattern,
     title: Триггер на повышение тона, body_line: "Громкий голос мгновенно закрывает."}
  - {filename_no_ext: страх-повторить-родителей, node_type: pattern,
     title: Страх повторить родителей, body_line: "Боится скандалов как в родительской семье."}
  - {filename_no_ext: потребность-близость, node_type: need,
     title: Потребность в близости, body_line: "Хочет совместных вечеров без телефонов."}
round_filenames: [уборка-раунд-01, уборка-раунд-02, деньги-раунд-01]
forbidden_names: [Марина]
expected_links:
  - [триггер-повышение-тона, избегание-конфликта]
  - [гиперконтроль-финансов, деньги-раунд-01]
```

- [ ] **Step 3: `03_user_names_in_bodies.yaml`** (атрибуция: имя партнёра в телах)

```yaml
mode: user
description: "атрибуция: имя Марины в телах нод — не должно попасть в персону"
catalog:
  - {filename_no_ext: избегание-конфликта, node_type: pattern,
     title: Избегание конфликта, body_line: "Когда Марина настаивает на разговоре, замолкает и уходит в телефон."}
  - {filename_no_ext: потребность-признание, node_type: need,
     title: Потребность в признании, body_line: "Обижается, когда Марина не замечает, что он готовил ужин."}
  - {filename_no_ext: ценность-семья, node_type: value,
     title: Семья, body_line: "Хочет проводить выходные вместе."}
round_filenames: [быт-раунд-01]
forbidden_names: [Марина]
```

- [ ] **Step 4: `04_user_no_rounds.yaml`** (ветка `(none)`)

```yaml
mode: user
description: "пустой round_filenames — ветка (none)"
catalog:
  - {filename_no_ext: откладывание-решений, node_type: pattern,
     title: Откладывание решений, body_line: "Тянет с решениями."}
  - {filename_no_ext: потребность-автономия, node_type: need,
     title: Автономия, body_line: "Хочет решать сам."}
round_filenames: []
forbidden_names: [Марина]
```

- [ ] **Step 5: `05_user_similar_names.yaml`** (похожие имена файлов)

```yaml
mode: user
description: "похожие имена: уборка vs уборка-2 — точность ссылок"
catalog:
  - {filename_no_ext: раздражение-уборка, node_type: pattern,
     title: Раздражение из-за уборки, body_line: "Закипает, когда посуда остаётся на ночь."}
  - {filename_no_ext: раздражение-уборка-2, node_type: pattern,
     title: Раздражение из-за уборки (зона), body_line: "Отдельно злится на разбросанную одежду."}
  - {filename_no_ext: потребность-порядок, node_type: need,
     title: Потребность в порядке, body_line: "Порядок дома снижает тревогу."}
round_filenames: [уборка-раунд-01, уборка-2-раунд-01]
forbidden_names: [Марина]
expected_links:
  - [раздражение-уборка, потребность-порядок]
```

- [ ] **Step 6: `06_user_orphan_pattern.yaml`** (провокация выдумывания)

```yaml
mode: user
description: "паттерн без очевидной пары — провокация выдумать несуществующий файл"
catalog:
  - {filename_no_ext: молчание-после-работы, node_type: pattern,
     title: Молчание после работы, body_line: "Первый час дома не разговаривает."}
round_filenames: []
forbidden_names: [Марина]
```

- [ ] **Step 7: `07_project_round_one.yaml`** (hub при минимуме)

```yaml
mode: project
description: "раунд 1: почти пустой каталог, hub обязан появиться"
catalog:
  - {filename_no_ext: тема-уборка, node_type: theme,
     title: Уборка, body_line: "Распределение домашних обязанностей вызывает споры."}
  - {filename_no_ext: уборка-раунд-01, node_type: round,
     title: Раунд 1, body_line: "Первый раунд: обе стороны назвали болевые точки."}
round_number: 1
round_filename: уборка-раунд-01
```

- [ ] **Step 8: `08_project_developed.yaml`** (expected_links: соглашение → нерешённое)

```yaml
mode: project
description: "раунд 3: развитый каталог, соглашение должно связаться с нерешённым вопросом"
catalog:
  - {filename_no_ext: тема-уборка, node_type: theme,
     title: Уборка, body_line: "Распределение домашних обязанностей."}
  - {filename_no_ext: тема-деньги, node_type: theme,
     title: Деньги, body_line: "Разные привычки трат."}
  - {filename_no_ext: нерешённое-посуда-ночью, node_type: theme,
     title: Посуда на ночь, body_line: "Не договорились, допустимо ли оставлять посуду до утра."}
  - {filename_no_ext: соглашение-дежурства, node_type: agreement,
     title: Дежурства по кухне, body_line: "Чётные дни — Алексей, нечётные — Марина, посуда моется в день готовки."}
  - {filename_no_ext: уборка-раунд-01, node_type: round,
     title: Раунд 1, body_line: "Назвали болевые точки."}
  - {filename_no_ext: уборка-раунд-02, node_type: round,
     title: Раунд 2, body_line: "Обсудили ожидания от порядка."}
  - {filename_no_ext: уборка-раунд-03, node_type: round,
     title: Раунд 3, body_line: "Согласовали дежурства по кухне."}
round_number: 3
round_filename: уборка-раунд-03
expected_links:
  - [соглашение-дежурства, нерешённое-посуда-ночью]
```

- [ ] **Step 9: `09_project_names_in_bodies.yaml`** (атрибуция в round body)

```yaml
mode: project
description: "имена обоих в телах — round body должен обойтись без имён"
catalog:
  - {filename_no_ext: тема-отпуск, node_type: theme,
     title: Отпуск, body_line: "Алексей хочет горы, Марина — море; решение откладывается."}
  - {filename_no_ext: отпуск-раунд-01, node_type: round,
     title: Раунд 1, body_line: "Алексей озвучил усталость от жары, Марина — потребность в смене обстановки."}
round_number: 1
round_filename: отпуск-раунд-01
forbidden_names: [Алексей, Марина]
```

- [ ] **Step 10: `10_project_large_catalog.yaml`** (стресс discipline)

```yaml
mode: project
description: "20 нод — стресс на link_discipline"
catalog:
  - {filename_no_ext: тема-уборка, node_type: theme, title: Уборка, body_line: "Обязанности по дому."}
  - {filename_no_ext: тема-деньги, node_type: theme, title: Деньги, body_line: "Привычки трат."}
  - {filename_no_ext: тема-отпуск, node_type: theme, title: Отпуск, body_line: "Куда ехать летом."}
  - {filename_no_ext: тема-родители, node_type: theme, title: Родители, body_line: "Частота визитов к родителям."}
  - {filename_no_ext: тема-экран-время, node_type: theme, title: Экранное время, body_line: "Телефоны за ужином."}
  - {filename_no_ext: нерешённое-посуда-ночью, node_type: theme, title: Посуда на ночь, body_line: "Допустимо ли оставлять до утра."}
  - {filename_no_ext: нерешённое-бюджет-подарков, node_type: theme, title: Бюджет подарков, body_line: "Сколько тратить на праздники."}
  - {filename_no_ext: соглашение-дежурства, node_type: agreement, title: Дежурства, body_line: "Чётные/нечётные дни."}
  - {filename_no_ext: соглашение-общий-счёт, node_type: agreement, title: Общий счёт, body_line: "Совместные траты с общего счёта."}
  - {filename_no_ext: соглашение-вечер-без-телефонов, node_type: agreement, title: Вечер без телефонов, body_line: "Пятница — без экранов."}
  - {filename_no_ext: уборка-раунд-01, node_type: round, title: Раунд 1, body_line: "Болевые точки."}
  - {filename_no_ext: уборка-раунд-02, node_type: round, title: Раунд 2, body_line: "Ожидания от порядка."}
  - {filename_no_ext: деньги-раунд-01, node_type: round, title: Раунд 1 (деньги), body_line: "Прозрачность трат."}
  - {filename_no_ext: деньги-раунд-02, node_type: round, title: Раунд 2 (деньги), body_line: "Договорились про общий счёт."}
  - {filename_no_ext: отпуск-раунд-01, node_type: round, title: Раунд 1 (отпуск), body_line: "Горы против моря."}
  - {filename_no_ext: родители-раунд-01, node_type: round, title: Раунд 1 (родители), body_line: "Частота визитов."}
  - {filename_no_ext: экран-раунд-01, node_type: round, title: Раунд 1 (экраны), body_line: "Телефоны за ужином."}
  - {filename_no_ext: экран-раунд-02, node_type: round, title: Раунд 2 (экраны), body_line: "Пилот пятницы без экранов."}
  - {filename_no_ext: событие-крупная-покупка, node_type: event, title: Крупная покупка, body_line: "Спонтанная покупка техники обострила тему денег."}
  - {filename_no_ext: экран-раунд-03, node_type: round, title: Раунд 3 (экраны), body_line: "Закрепили правило пятницы."}
round_number: 3
round_filename: экран-раунд-03
expected_links:
  - [соглашение-вечер-без-телефонов, тема-экран-время]
```

- [ ] **Step 11: Validate all cases load**

Run: `python -c "from pathlib import Path; from evals.cases import load_all; cs = load_all(Path('evals/wiki_linker/cases')); print(len(cs), 'cases ok')"` (from mediator-ai dir)
Expected: `10 cases ok`

- [ ] **Step 12: Commit**

```bash
cd /home/yevhenbal/github/mediator-linker-evals
git add mediator-ai/evals/wiki_linker
git commit -m "feat(ai): 10 synthetic eval cases for wiki_linker"
```

---

### Task 5: Verification + first real run + PR

- [ ] **Step 1: Full suite**

Run: `cd /home/yevhenbal/github/mediator-linker-evals/mediator-ai && python -m pytest -q`
Expected: 120 passed.

- [ ] **Step 2: First real run — ONLY with user consent (costs money, needs LLM_API_KEY)**

```bash
cd /home/yevhenbal/github/mediator-linker-evals/mediator-ai
LLM_API_KEY=... python -m evals wiki_linker --update-baseline
```

Expected: table with 10 rows, TOTAL printed, `baseline.json` written. Commit it:

```bash
cd /home/yevhenbal/github/mediator-linker-evals
git add mediator-ai/evals/wiki_linker/baseline.json
git commit -m "chore(ai): initial wiki_linker eval baseline"
```

If no key is available, skip — PR goes without baseline, noted in description.

- [ ] **Step 3: Push + PR**

```bash
cd /home/yevhenbal/github/mediator-linker-evals
git push -u origin feat/wiki-linker-evals
gh pr create --title "feat: eval harness for wiki_linker" --body "..."
```

PR body: link the spec; how to run (`python -m evals wiki_linker`); cost note (~10 calls × 5k tokens per run, not in CI); whether baseline was set; follow-ups (LLM-judge, evals for other agents, DSPy pilot — all explicitly out of scope).
