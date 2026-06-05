import pytest
from unittest.mock import AsyncMock, patch
from fastapi.testclient import TestClient


@pytest.fixture
def wiki_env(tmp_path, monkeypatch):
    monkeypatch.setattr("api.WIKI_BASE_PATH", str(tmp_path))
    proj = tmp_path / "projects" / "c1" / "сессии" / "поездка"
    proj.mkdir(parents=True)
    (proj / "поездка-раунд-01.md").write_text(
        "---\ntype: round\n---\n# Тема «Поездка» — раунд 1\nтело\n", encoding="utf-8")
    return tmp_path


def test_session_summary_returns_text_and_writes_milestone(wiki_env):
    from api import app
    client = TestClient(app)
    with patch("api.generate_session_summary",
               new=AsyncMock(return_value="## С чего вы начали\nИтоговый текст")):
        res = client.post("/session/summary", json={
            "contact_id": "c1", "session_slug": "поездка", "session_topic": "Поездка",
            "name_a": "Евгений", "name_b": "Ната", "gender_a": "male", "gender_b": "female",
            "rounds": [{"round_number": 1, "shared_report": "отчёт", "closing": "итог"}],
        })
    assert res.status_code == 200
    assert "Итоговый текст" in res.json()["summary"]

    milestone = wiki_env / "projects" / "c1" / "эволюция" / "решена-поездка.md"
    assert milestone.exists()
    content = milestone.read_text(encoding="utf-8")
    assert "type: milestone" in content
    assert "[[поездка-раунд-01]]" in content      # links to the session's rounds


def test_session_summary_empty_slug_400(wiki_env):
    from api import app
    client = TestClient(app)
    res = client.post("/session/summary", json={
        "contact_id": "c1", "session_slug": "", "session_topic": "x",
        "name_a": "", "name_b": "", "rounds": []})
    assert res.status_code == 400
