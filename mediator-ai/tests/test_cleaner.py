import pytest
from unittest.mock import AsyncMock, patch, MagicMock
from state import NvcData
from agents.cleaner import clean_nvc


@pytest.mark.asyncio
async def test_clean_nvc_returns_nvc_data():
    mock = MagicMock()
    mock.content = [MagicMock(text='{"facts":["произошёл спор"],"feelings":["обида"],"needs":["понимание"],"wishes":["мир"],"hidden_needs":[]}')]
    with patch("agents.cleaner.anthropic.AsyncAnthropic") as M:
        M.return_value.messages.create = AsyncMock(return_value=mock)
        raw = NvcData(facts=["ты всегда меня игнорируешь"], feelings=["злость"],
                      needs=["внимание"], wishes=["слушай меня"])
        result = await clean_nvc(raw)
    assert isinstance(result, NvcData)
    assert result.facts == ["произошёл спор"]
    assert result.feelings == ["обида"]
