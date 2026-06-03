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
             patch.object(api_module, "extract_project_nodes", new=AsyncMock(return_value=[])):
            response = client.post("/wiki/update-session", json={
                "relationship_id": "rel-001",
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
    response = client.post("/wiki/context", json={"user_id": "nobody", "relationship_id": ""})
    assert response.status_code == 200
    data = response.json()
    assert data["wiki_context"] == ""
    assert data["history_context"] == ""
