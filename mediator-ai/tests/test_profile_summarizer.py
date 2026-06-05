import pytest
from unittest.mock import AsyncMock, patch, MagicMock
from agents.profile_summarizer import extract_profile_nodes, _parse_nodes

MOCK_LLM_RESPONSE = """\
NODES
pattern|avoidance-stress.md|Avoidance Under Stress|avoidance,stress|0.8|Tends to withdraw when overwhelmed.
need|need-recognition.md|Need for Recognition|recognition|0.9|Needs acknowledgment of effort and presence.
END_NODES
"""


@pytest.mark.asyncio
async def test_extract_profile_nodes_returns_list():
    mock_choice = MagicMock()
    mock_choice.message.content = MOCK_LLM_RESPONSE
    mock_response = MagicMock()
    mock_response.choices = [mock_choice]

    with patch("agents.profile_summarizer.get_client") as mock_client:
        mock_client.return_value.chat.completions.create = AsyncMock(return_value=mock_response)
        nodes = await extract_profile_nodes(
            display_name="Alex",
            personal_summary="I feel unheard when we argue about work schedules.",
            round_number=1,
        )
    assert len(nodes) == 2
    assert nodes[0].node_type == "pattern"
    assert nodes[1].node_type == "need"
    assert nodes[0].confidence == 0.8
    assert nodes[0].folder == "паттерны"
    assert nodes[1].folder == "потребности"


def test_parse_nodes_handles_empty_response():
    assert _parse_nodes("NODES\nEND_NODES") == []


def test_parse_nodes_skips_malformed_lines():
    text = "NODES\nbadline\npattern|file.md|Title|tag|0.7|Body text.\nEND_NODES"
    nodes = _parse_nodes(text)
    assert len(nodes) == 1
    assert nodes[0].node_type == "pattern"


@pytest.mark.asyncio
async def test_extract_passes_existing_catalog_to_llm():
    mock_choice = MagicMock()
    mock_choice.message.content = "NODES\nEND_NODES"
    mock_response = MagicMock()
    mock_response.choices = [mock_choice]
    create = AsyncMock(return_value=mock_response)

    with patch("agents.profile_summarizer.get_client") as mock_client:
        mock_client.return_value.chat.completions.create = create
        await extract_profile_nodes(
            display_name="Alex", personal_summary="Summary.", round_number=2,
            existing_catalog="pattern-avoidance | pattern | Avoidance | Withdraws.",
        )
    user_msg = create.call_args.kwargs["messages"][1]["content"]
    assert "EXISTING NODES:" in user_msg
    assert "pattern-avoidance" in user_msg


def test_parse_nodes_ignores_seventh_field():
    text = "NODES\npattern|f.md|T|tag|0.7|Body.|stray-link\nEND_NODES"
    nodes = _parse_nodes(text)
    assert len(nodes) == 1
    assert nodes[0].links == []
