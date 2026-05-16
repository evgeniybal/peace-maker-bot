import asyncio
import pytest
from unittest.mock import AsyncMock, patch, MagicMock
from agents.report import generate_personal_report, generate_shared_report

COMMON = {"shared_needs": ["близость"], "shared_wishes": ["диалог"], "bridge_topics": ["Как?"]}
NVC_JSON = '{"facts":[],"feelings":["обида"],"needs":["уважение"],"wishes":["мир"]}'


def _mock_client(content: str) -> MagicMock:
    resp = MagicMock()
    resp.choices = [MagicMock(message=MagicMock(content=content, reasoning_content=None))]
    client = MagicMock()
    client.chat.completions.create = AsyncMock(return_value=resp)
    return client


@pytest.mark.asyncio
async def test_personal_report_returns_text():
    with patch("agents.report.get_client", return_value=_mock_client("Личный отчёт")):
        result = await generate_personal_report(NVC_JSON, COMMON)
    assert result == "Личный отчёт"


@pytest.mark.asyncio
async def test_shared_report_returns_text():
    with patch("agents.report.get_client", return_value=_mock_client("Общий отчёт")):
        result = await generate_shared_report(COMMON)
    assert result == "Общий отчёт"


@pytest.mark.asyncio
async def test_personal_report_falls_back_to_reasoning_content():
    resp = MagicMock()
    resp.choices = [MagicMock(message=MagicMock(content=None, reasoning_content="Из размышлений"))]
    client = MagicMock()
    client.chat.completions.create = AsyncMock(return_value=resp)
    with patch("agents.report.get_client", return_value=client):
        result = await generate_personal_report(NVC_JSON, COMMON)
    assert result == "Из размышлений"


@pytest.mark.asyncio
async def test_personal_report_retries_on_timeout():
    call_count = 0

    async def flaky_create(**kwargs):
        nonlocal call_count
        call_count += 1
        if call_count < 3:
            raise asyncio.TimeoutError()
        resp = MagicMock()
        resp.choices = [MagicMock(message=MagicMock(content="Успех", reasoning_content=None))]
        return resp

    client = MagicMock()
    client.chat.completions.create = flaky_create
    with patch("agents.report.get_client", return_value=client):
        result = await generate_personal_report(NVC_JSON, COMMON)
    assert result == "Успех"
    assert call_count == 3


@pytest.mark.asyncio
async def test_personal_report_returns_empty_after_all_timeouts():
    client = MagicMock()
    client.chat.completions.create = AsyncMock(side_effect=asyncio.TimeoutError())
    with patch("agents.report.get_client", return_value=client):
        result = await generate_personal_report(NVC_JSON, COMMON)
    assert result == ""


@pytest.mark.asyncio
async def test_common_ground_serialized_as_json_not_repr():
    captured_content = []

    async def capture(**kwargs):
        msg = kwargs["messages"][-1]["content"]
        captured_content.append(msg)
        resp = MagicMock()
        resp.choices = [MagicMock(message=MagicMock(content="ok", reasoning_content=None))]
        return resp

    client = MagicMock()
    client.chat.completions.create = capture
    common = {"shared_needs": ["близость"]}
    with patch("agents.report.get_client", return_value=client):
        await generate_personal_report(NVC_JSON, common)
    assert '"shared_needs"' in captured_content[0]   # JSON double-quoted keys
    assert "'" not in captured_content[0].split("Common:")[1]  # no Python repr single-quotes
