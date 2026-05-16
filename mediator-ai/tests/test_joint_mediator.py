import pytest
from unittest.mock import AsyncMock, MagicMock, patch
from agents.joint_mediator import get_joint_mediator_response

DIALOG_A = [{"role": "user", "content": "Мне было больно"}, {"role": "assistant", "content": "COACHING_COMPLETE {}"}]
DIALOG_B = [{"role": "user", "content": "Я не хотел обидеть"}, {"role": "assistant", "content": "COACHING_COMPLETE {}"}]
SHARED = "Раздел 1 — Что важно для вас обоих\nВы оба хотите уважения."


def _mock(content: str | None) -> MagicMock:
    resp = MagicMock()
    resp.choices = [MagicMock(message=MagicMock(content=content, reasoning_content=None))]
    client = MagicMock()
    client.chat.completions.create = AsyncMock(return_value=resp)
    return client


async def test_returns_response_when_llm_provides_one():
    with patch("agents.joint_mediator.get_client", return_value=_mock("Давайте начнём")):
        result = await get_joint_mediator_response(DIALOG_A, DIALOG_B, SHARED, [])
    assert result == "Давайте начнём"


async def test_returns_none_when_llm_says_silent():
    with patch("agents.joint_mediator.get_client", return_value=_mock("SILENT")):
        result = await get_joint_mediator_response(DIALOG_A, DIALOG_B, SHARED, [])
    assert result is None


async def test_returns_none_on_empty_response():
    with patch("agents.joint_mediator.get_client", return_value=_mock(None)):
        result = await get_joint_mediator_response(DIALOG_A, DIALOG_B, SHARED, [])
    assert result is None


async def test_joint_history_passed_to_llm():
    captured = []

    async def capture(**kwargs):
        captured.append(kwargs["messages"])
        resp = MagicMock()
        resp.choices = [MagicMock(message=MagicMock(content="SILENT", reasoning_content=None))]
        return resp

    client = MagicMock()
    client.chat.completions.create = capture
    history = [{"role": "participant", "content": "Я слышу тебя"}]
    with patch("agents.joint_mediator.get_client", return_value=client):
        await get_joint_mediator_response(DIALOG_A, DIALOG_B, SHARED, history)

    user_msg = next(m["content"] for m in captured[0] if m["role"] == "user")
    assert "Я слышу тебя" in user_msg


async def test_returns_reasoning_content_when_content_is_none():
    resp = MagicMock()
    resp.choices = [MagicMock(message=MagicMock(content=None, reasoning_content="Давайте поговорим"))]
    client = MagicMock()
    client.chat.completions.create = AsyncMock(return_value=resp)
    with patch("agents.joint_mediator.get_client", return_value=client):
        result = await get_joint_mediator_response(DIALOG_A, DIALOG_B, SHARED, [])
    assert result == "Давайте поговорим"
