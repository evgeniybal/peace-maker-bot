import pytest
from unittest.mock import AsyncMock, patch, MagicMock
from state import NvcData
from agents.cleaner import clean_nvc


@pytest.mark.asyncio
async def test_clean_nvc_returns_nvc_data():
    mock = MagicMock()
    mock.choices = [MagicMock(message=MagicMock(content='{"facts":["произошёл спор"],"feelings":["обида"],"needs":["понимание"],"wishes":["мир"],"hidden_needs":[]}'))]
    mock_client = MagicMock()
    mock_client.chat.completions.create = AsyncMock(return_value=mock)
    with patch("agents.cleaner.get_client", return_value=mock_client):
        raw = NvcData(facts=["ты всегда меня игнорируешь"], feelings=["злость"],
                      needs=["внимание"], wishes=["слушай меня"])
        result = await clean_nvc(raw)
    assert isinstance(result, NvcData)
    assert result.facts == ["произошёл спор"]
    assert result.feelings == ["обида"]
