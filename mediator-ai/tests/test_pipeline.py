import pytest
from unittest.mock import AsyncMock, patch, MagicMock
from state import NvcData
from pipeline import _extract_nvc, _validate_nvc, run_synthesis


DIALOG_WITH_SIGNAL = [
    {"role": "user", "content": "Мне больно"},
    {"role": "assistant", "content": 'COACHING_COMPLETE {"facts":["спор"],"feelings":["обида"],"needs":["уважение"],"wishes":["мир"]}'},
]

DIALOG_WITHOUT_SIGNAL = [
    {"role": "user", "content": "Мне больно"},
    {"role": "assistant", "content": "Расскажи подробнее"},
]


def test_extract_nvc_finds_signal():
    result = _extract_nvc(DIALOG_WITH_SIGNAL)
    assert result.facts == ["спор"]
    assert result.feelings == ["обида"]
    assert result.needs == ["уважение"]
    assert result.wishes == ["мир"]


def test_extract_nvc_returns_empty_when_missing():
    result = _extract_nvc(DIALOG_WITHOUT_SIGNAL)
    assert result.facts == []
    assert result.feelings == []
    assert result.needs == []


def test_extract_nvc_uses_last_signal():
    dialog = [
        {"role": "assistant", "content": 'COACHING_COMPLETE {"facts":["first"],"feelings":[],"needs":[],"wishes":[]}'},
        {"role": "user", "content": "follow-up"},
        {"role": "assistant", "content": 'COACHING_COMPLETE {"facts":["second"],"feelings":[],"needs":[],"wishes":[]}'},
    ]
    result = _extract_nvc(dialog)
    assert result.facts == ["second"]


def test_validate_nvc_raises_on_empty():
    empty = NvcData(facts=[], feelings=[], needs=[], wishes=[])
    with pytest.raises(ValueError, match="Participant A"):
        _validate_nvc(empty, "Participant A")


def test_validate_nvc_passes_when_has_needs():
    nvc = NvcData(facts=[], feelings=[], needs=["уважение"], wishes=[])
    _validate_nvc(nvc, "Participant A")  # should not raise


@pytest.mark.asyncio
async def test_run_synthesis_raises_on_missing_signal():
    with pytest.raises(ValueError, match="Participant A coaching data is empty"):
        await run_synthesis(DIALOG_WITHOUT_SIGNAL, DIALOG_WITH_SIGNAL)


@pytest.mark.asyncio
async def test_run_synthesis_produces_output():
    nvc = NvcData(facts=["спор"], feelings=["обида"], needs=["уважение"], wishes=["мир"])
    common = {"shared_needs": ["уважение"], "shared_wishes": ["мир"], "bridge_topics": ["Как?"]}

    mock_response = MagicMock()
    mock_response.choices = [MagicMock(message=MagicMock(content="Отчёт", reasoning_content=None))]
    mock_client = MagicMock()
    mock_client.chat.completions.create = AsyncMock(return_value=mock_response)

    with patch("agents.cleaner.get_client", return_value=mock_client), \
         patch("agents.needs_extractor.get_client", return_value=mock_client), \
         patch("agents.mediator.get_client", return_value=mock_client), \
         patch("agents.report.get_client", return_value=mock_client), \
         patch("agents.cleaner.clean_nvc", AsyncMock(return_value=nvc)), \
         patch("agents.needs_extractor.extract_hidden_needs", AsyncMock(return_value=nvc)), \
         patch("agents.mediator.find_common_ground", AsyncMock(return_value=common)):
        result = await run_synthesis(DIALOG_WITH_SIGNAL, DIALOG_WITH_SIGNAL)

    assert result["report_a"]
    assert result["report_b"]
    assert result["shared_report"]
