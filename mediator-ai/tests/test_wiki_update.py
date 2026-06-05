import os
import pytest
from unittest.mock import AsyncMock, patch

os.environ.setdefault("WIKI_BASE_PATH", "/tmp/test-wiki-update")


def test_wiki_update_session_returns_200(tmp_path):
    os.environ["WIKI_BASE_PATH"] = str(tmp_path)

    with patch("agents.profile_summarizer.get_client"), \
         patch("agents.project_summarizer.get_client"):
        from fastapi.testclient import TestClient

        # Reload api module to pick up patched env
        import importlib
        import api as api_module
        api_module.WIKI_BASE_PATH = str(tmp_path)

        client = TestClient(api_module.app)

        with patch.object(api_module, "extract_profile_nodes", new=AsyncMock(return_value=[])), \
             patch.object(api_module, "extract_project_nodes", new=AsyncMock(return_value=[])), \
             patch.object(api_module, "link_user_wiki", new=AsyncMock(return_value=("", {}))), \
             patch.object(api_module, "link_project_wiki", new=AsyncMock(return_value=("", {}))):
            response = client.post("/wiki/update-session", json={
                "contact_id": "rel-001",
                "session_slug": "уборка",
                "session_topic": "Уборка",
                "round_number": 1,
                "participants": [
                    {"user_id": "user-a", "display_name": "Alex", "personal_summary": "I feel unheard."},
                    {"user_id": "user-b", "display_name": "Sam", "personal_summary": "I feel dismissed."},
                ],
                "shared_report": "Both feel communication is exhausting.",
                "name_a": "Alex",
                "name_b": "Sam",
            })
    assert response.status_code == 200
    data = response.json()
    assert "nodes_written" in data
    assert data["nodes_written"] == 1  # just the round node when summarizers return []


def test_wiki_context_empty_returns_empty_strings(tmp_path):
    os.environ["WIKI_BASE_PATH"] = str(tmp_path)
    import api as api_module
    api_module.WIKI_BASE_PATH = str(tmp_path)
    from fastapi.testclient import TestClient
    client = TestClient(api_module.app)
    response = client.post("/wiki/context", json={"user_id": "nobody", "contact_id": ""})
    assert response.status_code == 200
    data = response.json()
    assert data["wiki_context"] == ""
    assert data["history_context"] == ""


def test_wiki_update_two_pass_writes_hubs_and_links(tmp_path):
    os.environ["WIKI_BASE_PATH"] = str(tmp_path)
    import api as api_module
    api_module.WIKI_BASE_PATH = str(tmp_path)
    from fastapi.testclient import TestClient
    from wiki_writer import WikiNode

    client = TestClient(api_module.app)

    def make_node(owner_type, folder, filename, node_type):
        return WikiNode(owner_type=owner_type, owner_id="", folder=folder,
                        filename=filename, title=filename, node_type=node_type,
                        tags=[], confidence=0.8, body="Body.")

    profile_nodes = [make_node("user", "patterns", "pattern-avoidance.md", "pattern")]
    project_nodes = [make_node("project", "themes", "theme-boundaries.md", "theme")]

    with patch.object(api_module, "extract_profile_nodes",
                      new=AsyncMock(return_value=profile_nodes)), \
         patch.object(api_module, "extract_project_nodes",
                      new=AsyncMock(return_value=project_nodes)), \
         patch.object(api_module, "link_user_wiki",
                      new=AsyncMock(return_value=(
                          "Портрет Алекса.", {"pattern-avoidance": ["уборка-раунд-01"]}))), \
         patch.object(api_module, "link_project_wiki",
                      new=AsyncMock(return_value=(
                          "Итог раунда.", {"уборка-раунд-01": ["theme-boundaries"]}))):
        response = client.post("/wiki/update-session", json={
            "contact_id": "rel-1",
            "session_slug": "уборка",
            "session_topic": "Уборка",
            "round_number": 1,
            "participants": [
                {"user_id": "user-a", "display_name": "Alex", "personal_summary": "S."},
            ],
            "shared_report": "Shared report text.",
            "name_a": "Alex", "name_b": "Sam",
        })
    assert response.status_code == 200

    persona = (tmp_path / "users" / "user-a" / "персона.md").read_text()
    assert "Портрет Алекса." in persona
    assert "[[pattern-avoidance]]" in persona

    pattern = (tmp_path / "users" / "user-a" / "patterns" / "pattern-avoidance.md").read_text()
    assert "[[уборка-раунд-01]]" in pattern

    round_hub = (tmp_path / "projects" / "rel-1" / "сессии" / "уборка" / "уборка-раунд-01.md").read_text()
    assert "Итог раунда." in round_hub
    assert "[[theme-boundaries]]" in round_hub


def test_wiki_update_extracted_nodes_link_to_round_deterministically(tmp_path):
    """Nodes extracted this round must link to the round hub even when the
    LLM linker returns nothing — provenance is pipeline knowledge, not LLM's."""
    os.environ["WIKI_BASE_PATH"] = str(tmp_path)
    import api as api_module
    api_module.WIKI_BASE_PATH = str(tmp_path)
    from fastapi.testclient import TestClient
    from wiki_writer import WikiNode

    client = TestClient(api_module.app)
    node = WikiNode(owner_type="user", owner_id="", folder="паттерны",
                    filename="замыкание-в-обиде.md", title="Замыкание", node_type="pattern",
                    tags=[], confidence=0.8, body="Body.")

    with patch.object(api_module, "extract_profile_nodes",
                      new=AsyncMock(return_value=[node])), \
         patch.object(api_module, "extract_project_nodes",
                      new=AsyncMock(return_value=[])), \
         patch.object(api_module, "link_user_wiki",
                      new=AsyncMock(return_value=("", {}))), \
         patch.object(api_module, "link_project_wiki",
                      new=AsyncMock(return_value=("", {}))):
        response = client.post("/wiki/update-session", json={
            "contact_id": "rel-3", "session_slug": "поездка", "session_topic": "Поездка",
            "round_number": 1,
            "participants": [
                {"user_id": "user-d", "display_name": "D", "personal_summary": "S."}],
            "shared_report": "R.", "name_a": "D", "name_b": "E",
        })
    assert response.status_code == 200
    pattern = (tmp_path / "users" / "user-d" / "паттерны" / "замыкание-в-обиде.md").read_text()
    assert "[[поездка-раунд-01]]" in pattern


def test_wiki_update_round_link_merges_with_llm_links(tmp_path):
    """The deterministic round link is appended to LLM links, not replacing them."""
    os.environ["WIKI_BASE_PATH"] = str(tmp_path)
    import api as api_module
    api_module.WIKI_BASE_PATH = str(tmp_path)
    from fastapi.testclient import TestClient
    from wiki_writer import WikiNode

    client = TestClient(api_module.app)

    def make_user_node(filename):
        return WikiNode(owner_type="user", owner_id="", folder="паттерны",
                        filename=filename, title=filename, node_type="pattern",
                        tags=[], confidence=0.8, body="Body.")

    nodes = [make_user_node("pattern-a.md"), make_user_node("pattern-b.md")]

    with patch.object(api_module, "extract_profile_nodes",
                      new=AsyncMock(return_value=nodes)), \
         patch.object(api_module, "extract_project_nodes",
                      new=AsyncMock(return_value=[])), \
         patch.object(api_module, "link_user_wiki",
                      new=AsyncMock(return_value=(
                          "Портрет.", {"pattern-a": ["pattern-b"]}))), \
         patch.object(api_module, "link_project_wiki",
                      new=AsyncMock(return_value=("", {}))):
        response = client.post("/wiki/update-session", json={
            "contact_id": "rel-4", "session_slug": "поездка", "session_topic": "Поездка",
            "round_number": 2,
            "participants": [
                {"user_id": "user-e", "display_name": "E", "personal_summary": "S."}],
            "shared_report": "R.", "name_a": "E", "name_b": "F",
        })
    assert response.status_code == 200
    pattern_a = (tmp_path / "users" / "user-e" / "паттерны" / "pattern-a.md").read_text()
    assert "[[pattern-b]]" in pattern_a
    assert "[[поездка-раунд-02]]" in pattern_a
    pattern_b = (tmp_path / "users" / "user-e" / "паттерны" / "pattern-b.md").read_text()
    assert "[[поездка-раунд-02]]" in pattern_b


def test_wiki_update_invalid_links_dropped(tmp_path):
    os.environ["WIKI_BASE_PATH"] = str(tmp_path)
    import api as api_module
    api_module.WIKI_BASE_PATH = str(tmp_path)
    from fastapi.testclient import TestClient
    from wiki_writer import WikiNode

    client = TestClient(api_module.app)
    node = WikiNode(owner_type="user", owner_id="", folder="patterns",
                    filename="pattern-x.md", title="X", node_type="pattern",
                    tags=[], confidence=0.8, body="Body.")

    with patch.object(api_module, "extract_profile_nodes",
                      new=AsyncMock(return_value=[node])), \
         patch.object(api_module, "extract_project_nodes",
                      new=AsyncMock(return_value=[])), \
         patch.object(api_module, "link_user_wiki",
                      new=AsyncMock(return_value=(
                          "Портрет.", {"pattern-x": ["ghost-node"]}))), \
         patch.object(api_module, "link_project_wiki",
                      new=AsyncMock(return_value=("", {}))):
        response = client.post("/wiki/update-session", json={
            "contact_id": "rel-2", "session_slug": "уборка", "session_topic": "Уборка",
            "round_number": 1,
            "participants": [
                {"user_id": "user-c", "display_name": "C", "personal_summary": "S."}],
            "shared_report": "R.", "name_a": "C", "name_b": "D",
        })
    assert response.status_code == 200
    pattern = (tmp_path / "users" / "user-c" / "patterns" / "pattern-x.md").read_text()
    assert "ghost-node" not in pattern


def test_wiki_update_session_empty_slug_returns_400(tmp_path):
    os.environ["WIKI_BASE_PATH"] = str(tmp_path)
    import api as api_module
    api_module.WIKI_BASE_PATH = str(tmp_path)
    from fastapi.testclient import TestClient
    client = TestClient(api_module.app)
    response = client.post("/wiki/update-session", json={
        "contact_id": "rel-001",
        "session_slug": "",
        "session_topic": "Уборка",
        "round_number": 1,
        "participants": [],
        "shared_report": "Report.",
    })
    assert response.status_code == 400
    assert response.json()["detail"] == "session_slug is required"


def test_wiki_context_persona_first(tmp_path):
    os.environ["WIKI_BASE_PATH"] = str(tmp_path)
    import api as api_module
    api_module.WIKI_BASE_PATH = str(tmp_path)
    from fastapi.testclient import TestClient
    from wiki_writer import WikiWriter, WikiNode

    writer = WikiWriter(str(tmp_path))
    writer.write(WikiNode(owner_type="user", owner_id="u9", folder="patterns",
                          filename="aaa-pattern.md", title="AAA", node_type="pattern",
                          tags=[], confidence=0.8, body="Pattern body."))
    writer.write(WikiNode(owner_type="user", owner_id="u9", folder="",
                          filename="персона.md", title="U9", node_type="persona",
                          tags=[], confidence=1.0, body="Persona portrait."))

    client = TestClient(api_module.app)
    response = client.post("/wiki/context", json={"user_id": "u9", "contact_id": ""})
    ctx = response.json()["wiki_context"]
    assert ctx.index("Persona portrait.") < ctx.index("Pattern body.")
