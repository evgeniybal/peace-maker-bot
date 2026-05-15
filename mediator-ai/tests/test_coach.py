import pytest
from unittest.mock import AsyncMock, patch, MagicMock
from agents.coach import get_coach_response


@pytest.mark.asyncio
async def test_returns_message_and_flag():
    mock = MagicMock()
    mock.content = [MagicMock(text="Расскажи подробнее, что именно произошло?")]
    with patch("agents.coach.anthropic.AsyncAnthropic") as M:
        M.return_value.messages.create = AsyncMock(return_value=mock)
        result = await get_coach_response("Ольга", [{"role": "user", "content": "Мы поспорили"}])
    assert "message" in result
    assert isinstance(result["is_complete"], bool)


@pytest.mark.asyncio
async def test_detects_coaching_complete():
    mock = MagicMock()
    mock.content = [MagicMock(text='COACHING_COMPLETE {"facts":["спор"],"feelings":["обида"],"needs":["понимание"],"wishes":["мир"]}')]
    with patch("agents.coach.anthropic.AsyncAnthropic") as M:
        M.return_value.messages.create = AsyncMock(return_value=mock)
        result = await get_coach_response("Ольга", [])
    assert result["is_complete"] is True
    assert "nvc_json" in result
