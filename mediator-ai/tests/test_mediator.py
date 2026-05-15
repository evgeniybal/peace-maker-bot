import pytest
from unittest.mock import AsyncMock, patch, MagicMock
from state import NvcData
from agents.mediator import find_common_ground


@pytest.mark.asyncio
async def test_returns_bridge_topics():
    mock = MagicMock()
    mock.content = [MagicMock(text='{"shared_needs":["близость"],"shared_wishes":["диалог"],"bridge_topics":["Как мы можем уделять время друг другу?"]}')]
    with patch("agents.mediator.anthropic.AsyncAnthropic") as M:
        M.return_value.messages.create = AsyncMock(return_value=mock)
        nvc = NvcData(facts=[], feelings=["одиночество"], needs=["близость"], wishes=["время вместе"])
        result = await find_common_ground(nvc, nvc)
    assert "bridge_topics" in result
    assert isinstance(result["bridge_topics"], list)
