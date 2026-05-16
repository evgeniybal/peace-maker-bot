import pytest
from unittest.mock import AsyncMock, MagicMock, patch
from agents.coach import SYSTEM, get_coach_response


def test_system_prompt_has_blindspot_trigger():
    assert "двух или более" in SYSTEM or "2 или более" in SYSTEM or "два или более" in SYSTEM


def test_system_prompt_has_redirecting_question():
    assert "Ты много рассказал" in SYSTEM


def test_system_prompt_asks_blindspot_only_once():
    assert "однократно" in SYSTEM or "один раз" in SYSTEM or "только один" in SYSTEM


def test_system_prompt_has_self_awareness_acknowledgment():
    assert "честно смотришь на свою роль" in SYSTEM


@pytest.mark.asyncio
async def test_get_coach_response_returns_expected_shape():
    resp = MagicMock()
    resp.choices = [MagicMock()]
    resp.choices[0].message.content = "Расскажи, что произошло?"
    resp.choices[0].message.reasoning_content = None

    with patch("agents.coach.get_client", return_value=MagicMock(
        chat=MagicMock(completions=MagicMock(create=AsyncMock(return_value=resp)))
    )):
        result = await get_coach_response("Анна", [])

    assert "message" in result
    assert "is_complete" in result
    assert result["is_complete"] is False
