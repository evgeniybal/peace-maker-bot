import pytest
from unittest.mock import AsyncMock, patch
from httpx import AsyncClient, ASGITransport
from api import app


@pytest.mark.asyncio
async def test_coach_endpoint_returns_message():
    with patch("api.get_coach_response", new_callable=AsyncMock) as mock:
        mock.return_value = {"message": "Расскажи подробнее", "is_complete": False}
        async with AsyncClient(transport=ASGITransport(app=app), base_url="http://test") as c:
            r = await c.post("/coach/message", json={"display_name": "Ольга", "dialog": []})
    assert r.status_code == 200
    assert r.json()["is_complete"] is False


@pytest.mark.asyncio
async def test_synthesize_endpoint_returns_reports():
    with patch("api.run_synthesis", new_callable=AsyncMock) as mock:
        mock.return_value = {
            "report_a": "отчёт A", "report_b": "отчёт B",
            "shared_report": "общий", "common_themes_json": "[]"
        }
        async with AsyncClient(transport=ASGITransport(app=app), base_url="http://test") as c:
            r = await c.post("/synthesize", json={"dialog_a": [], "dialog_b": []})
    assert r.status_code == 200
    assert "report_a" in r.json()
