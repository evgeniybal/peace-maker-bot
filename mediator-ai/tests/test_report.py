import asyncio
import pytest
from unittest.mock import AsyncMock, patch, MagicMock
from agents.report import generate_personal_report, generate_shared_report

COMMON = {"shared_needs": ["близость"], "shared_wishes": ["диалог"], "bridge_topics": ["Как?"]}
NVC_JSON = '{"facts":[],"feelings":["обида"],"needs":["уважение"],"wishes":["мир"]}'

DIALOG = [
    {"role": "assistant", "content": "Расскажи, что произошло?"},
    {"role": "user", "content": "Он не пришёл на нашу встречу"},
    {"role": "assistant", "content": "COACHING_COMPLETE {\"facts\":[],\"feelings\":[],\"needs\":[],\"wishes\":[]}"},
]


def _mock_client(content: str) -> MagicMock:
    resp = MagicMock()
    resp.choices = [MagicMock(message=MagicMock(content=content, reasoning_content=None))]
    client = MagicMock()
    client.chat.completions.create = AsyncMock(return_value=resp)
    return client


@pytest.mark.asyncio
async def test_personal_report_returns_text():
    with patch("agents.report.get_client", return_value=_mock_client("Личный отчёт")):
        result = await generate_personal_report(NVC_JSON, COMMON, [])
    assert result == "Личный отчёт"


@pytest.mark.asyncio
async def test_shared_report_returns_text():
    with patch("agents.report.get_client", return_value=_mock_client("Общий отчёт")):
        result = await generate_shared_report(COMMON)
    assert result == "Общий отчёт"


@pytest.mark.asyncio
async def test_shared_report_retries_on_timeout():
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
        result = await generate_shared_report(COMMON)
    assert result == "Успех"
    assert call_count == 3


@pytest.mark.asyncio
async def test_shared_report_returns_empty_after_all_timeouts():
    client = MagicMock()
    client.chat.completions.create = AsyncMock(side_effect=asyncio.TimeoutError())
    with patch("agents.report.get_client", return_value=client):
        result = await generate_shared_report(COMMON)
    assert result == ""


@pytest.mark.asyncio
async def test_personal_report_falls_back_to_reasoning_content():
    resp = MagicMock()
    resp.choices = [MagicMock(message=MagicMock(content=None, reasoning_content="Из размышлений"))]
    client = MagicMock()
    client.chat.completions.create = AsyncMock(return_value=resp)
    with patch("agents.report.get_client", return_value=client):
        result = await generate_personal_report(NVC_JSON, COMMON, [])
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
        result = await generate_personal_report(NVC_JSON, COMMON, [])
    assert result == "Успех"
    assert call_count == 3


@pytest.mark.asyncio
async def test_personal_report_returns_empty_after_all_timeouts():
    client = MagicMock()
    client.chat.completions.create = AsyncMock(side_effect=asyncio.TimeoutError())
    with patch("agents.report.get_client", return_value=client):
        result = await generate_personal_report(NVC_JSON, COMMON, [])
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
        await generate_personal_report(NVC_JSON, common, [])
    assert '"shared_needs"' in captured_content[0]   # JSON double-quoted keys
    assert "{'shared_needs'" not in captured_content[0]  # no Python repr single-quotes


@pytest.mark.asyncio
async def test_personal_report_includes_dialog_text_in_llm_call():
    """Dialog content must appear in the user message sent to the LLM."""
    captured = []

    async def capture(**kwargs):
        captured.append(kwargs["messages"])
        resp = MagicMock()
        resp.choices = [MagicMock(message=MagicMock(content="Отчёт", reasoning_content=None))]
        return resp

    client = MagicMock()
    client.chat.completions.create = capture
    with patch("agents.report.get_client", return_value=client):
        await generate_personal_report(NVC_JSON, COMMON, DIALOG)

    user_msg = next(m["content"] for m in captured[0] if m["role"] == "user")
    assert "Он не пришёл на нашу встречу" in user_msg


@pytest.mark.asyncio
async def test_personal_report_excludes_coaching_complete_from_dialog():
    """COACHING_COMPLETE lines must not appear in the dialog context sent to LLM."""
    captured = []

    async def capture(**kwargs):
        captured.append(kwargs["messages"])
        resp = MagicMock()
        resp.choices = [MagicMock(message=MagicMock(content="Отчёт", reasoning_content=None))]
        return resp

    client = MagicMock()
    client.chat.completions.create = capture
    with patch("agents.report.get_client", return_value=client):
        await generate_personal_report(NVC_JSON, COMMON, DIALOG)

    user_msg = next(m["content"] for m in captured[0] if m["role"] == "user")
    assert "COACHING_COMPLETE" not in user_msg


@pytest.mark.asyncio
async def test_personal_report_has_ample_token_budget():
    """Reasoning models spend tokens on hidden reasoning, so reports need
    generous headroom or they return empty (finish_reason=length)."""
    captured = []

    async def capture(**kwargs):
        captured.append(kwargs)
        resp = MagicMock()
        resp.choices = [MagicMock(message=MagicMock(content="Отчёт", reasoning_content=None))]
        return resp

    client = MagicMock()
    client.chat.completions.create = capture
    with patch("agents.report.get_client", return_value=client):
        await generate_personal_report(NVC_JSON, COMMON, [])

    assert captured[0]["max_tokens"] >= 4000


@pytest.mark.asyncio
async def test_shared_report_has_ample_token_budget():
    captured = []

    async def capture(**kwargs):
        captured.append(kwargs)
        resp = MagicMock()
        resp.choices = [MagicMock(message=MagicMock(content="Общий", reasoning_content=None))]
        return resp

    client = MagicMock()
    client.chat.completions.create = capture
    with patch("agents.report.get_client", return_value=client):
        await generate_shared_report(COMMON)

    assert captured[0]["max_tokens"] >= 4000


def test_personal_sys_has_two_named_sections():
    from agents.report import PERSONAL_SYS
    assert "Раздел 1" in PERSONAL_SYS
    assert "Раздел 2" in PERSONAL_SYS
    assert "честная мысль" in PERSONAL_SYS or "Одна честная" in PERSONAL_SYS


def test_shared_sys_has_three_named_sections():
    from agents.report import SHARED_SYS
    assert "Раздел 1" in SHARED_SYS
    assert "Раздел 2" in SHARED_SYS
    assert "Раздел 3" in SHARED_SYS
    assert "вопроса для разговора" in SHARED_SYS or "Три вопроса" in SHARED_SYS
