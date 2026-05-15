import pytest
from unittest.mock import AsyncMock, patch, MagicMock
from agents.coach import get_coach_response


@pytest.mark.asyncio
async def test_returns_message_and_flag():
    mock = MagicMock()
    mock.choices = [MagicMock(message=MagicMock(content="Расскажи подробнее, что именно произошло?"))]
    mock_client = MagicMock()
    mock_client.chat.completions.create = AsyncMock(return_value=mock)
    with patch("agents.coach.get_client", return_value=mock_client):
        result = await get_coach_response("Ольга", [{"role": "user", "content": "Мы поспорили"}])
    assert "message" in result
    assert isinstance(result["is_complete"], bool)


@pytest.mark.asyncio
async def test_detects_coaching_complete():
    mock = MagicMock()
    mock.choices = [MagicMock(message=MagicMock(content='COACHING_COMPLETE {"facts":["спор"],"feelings":["обида"],"needs":["понимание"],"wishes":["мир"]}'))]
    mock_client = MagicMock()
    mock_client.chat.completions.create = AsyncMock(return_value=mock)
    with patch("agents.coach.get_client", return_value=mock_client):
        result = await get_coach_response("Ольга", [])
    assert result["is_complete"] is True
    assert "nvc_json" in result
