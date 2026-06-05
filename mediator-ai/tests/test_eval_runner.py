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
