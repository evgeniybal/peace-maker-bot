import pytest
from unittest.mock import AsyncMock, patch, MagicMock
from agents.project_summarizer import extract_project_nodes, _parse_nodes

MOCK_RESPONSE = """\
NODES
theme|communication-fatigue.md|Communication Fatigue|communication,fatigue|0.9|Both partners feel exhausted by repeated misunderstandings.
agreement|tuesday-checkins.md|Tuesday Check-ins Agreement|agreement,routine|1.0|Agreed to have a dedicated check-in every Tuesday evening.
END_NODES
"""


@pytest.mark.asyncio
async def test_extract_project_nodes_returns_nodes():
    mock_choice = MagicMock()
    mock_choice.message.content = MOCK_RESPONSE
    mock_response = MagicMock()
    mock_response.choices = [mock_choice]

    with patch("agents.project_summarizer.get_client") as mock_client:
        mock_client.return_value.chat.completions.create = AsyncMock(return_value=mock_response)
        nodes = await extract_project_nodes(
            shared_report="Both feel communication is exhausting. Agreed on Tuesday check-ins.",
            name_a="Alex",
            name_b="Sam",
            round_number=1,
        )
    assert len(nodes) == 2
    assert nodes[0].node_type == "theme"
    assert nodes[0].folder == "themes"
    assert nodes[1].node_type == "agreement"
    assert nodes[1].folder == "agreements"
    assert nodes[1].confidence == 1.0


def test_parse_nodes_empty():
    assert _parse_nodes("NODES\nEND_NODES") == []


@pytest.mark.asyncio
async def test_project_extract_passes_existing_catalog():
    mock_choice = MagicMock()
    mock_choice.message.content = "NODES\nEND_NODES"
    mock_response = MagicMock()
    mock_response.choices = [mock_choice]
    create = AsyncMock(return_value=mock_response)

    with patch("agents.project_summarizer.get_client") as mock_client:
        mock_client.return_value.chat.completions.create = create
        await extract_project_nodes(
            shared_report="Report.", name_a="A", name_b="B", round_number=2,
            existing_catalog="theme-trust | theme | Trust | Both value trust.",
        )
    user_msg = create.call_args.kwargs["messages"][1]["content"]
    assert "EXISTING NODES:" in user_msg
    assert "theme-trust" in user_msg


def test_project_parse_ignores_seventh_field():
    text = "NODES\ntheme|f.md|T|tag|0.7|Body.|stray\nEND_NODES"
    nodes = _parse_nodes(text)
    assert nodes[0].links == []
