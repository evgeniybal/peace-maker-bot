import pytest
from fastapi.testclient import TestClient


@pytest.fixture
def wiki_env(tmp_path, monkeypatch):
    monkeypatch.setattr("api.WIKI_BASE_PATH", str(tmp_path))
    # persona node
    user_dir = tmp_path / "users" / "u1"
    user_dir.mkdir(parents=True)
    (user_dir / "персона.md").write_text(
        "---\ntype: persona\n---\n# Ольга\nПортрет\n", encoding="utf-8")
    # contact wiki: two sessions + pair-level theme
    proj = tmp_path / "projects" / "c1"
    (proj / "сессии" / "уборка").mkdir(parents=True)
    (proj / "сессии" / "отпуск").mkdir(parents=True)
    (proj / "сессии" / "уборка-2").mkdir(parents=True)
    (proj / "темы").mkdir(parents=True)
    (proj / "эволюция").mkdir(parents=True)
    (proj / "сессии" / "уборка" / "уборка-раунд-01.md").write_text(
        "---\ntype: round\n---\n# Тема «Уборка» — раунд 1\nИтог уборки\n", encoding="utf-8")
    (proj / "сессии" / "отпуск" / "отпуск-раунд-01.md").write_text(
        "---\ntype: round\n---\n# Тема «Отпуск» — раунд 1\nИтог отпуска\n", encoding="utf-8")
    (proj / "сессии" / "уборка-2" / "уборка-2-раунд-01.md").write_text(
        "---\ntype: round\n---\n# Тема «Уборка-2» — раунд 1\nИтог уборки-два\n", encoding="utf-8")
    (proj / "темы" / "взаимные-упрёки.md").write_text(
        "---\ntype: theme\n---\n# Взаимные упрёки\nПаттерн пары\n", encoding="utf-8")
    (proj / "эволюция" / "решена-уборка.md").write_text(
        "---\ntype: milestone\n---\n# Решена тема «Уборка»\nВеха уборки\n", encoding="utf-8")
    return tmp_path


def test_context_scopes_history_to_current_session_plus_pair_themes(wiki_env):
    from api import app
    client = TestClient(app)
    res = client.post("/wiki/context", json={
        "user_id": "u1", "contact_id": "c1", "session_slug": "уборка"})
    assert res.status_code == 200
    data = res.json()
    assert "Портрет" in data["wiki_context"]
    assert "Итог уборки" in data["history_context"]        # current session round
    assert "Взаимные упрёки" in data["history_context"]    # pair-level theme
    assert "Веха уборки" in data["history_context"]        # resolved-topic milestone
    assert "Итог отпуска" not in data["history_context"]   # OTHER session excluded
    assert "Итог уборки-два" not in data["history_context"]  # prefix-overlapping session excluded


def test_context_without_session_slug_returns_pair_themes_only(wiki_env):
    from api import app
    client = TestClient(app)
    res = client.post("/wiki/context", json={"user_id": "u1", "contact_id": "c1"})
    data = res.json()
    assert "Взаимные упрёки" in data["history_context"]
    assert "Веха уборки" in data["history_context"]        # resolved-topic milestone
    assert "Итог уборки" not in data["history_context"]
