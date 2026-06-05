import pytest
from unittest.mock import AsyncMock, patch, MagicMock
from agents.wiki_linker import (
    link_user_wiki, link_project_wiki, parse_linker_output, validate_links,
)

USER_LLM_OUTPUT = """\
PERSONA
Алекс — вдумчивый человек, склонный к избеганию при стрессе.
END_PERSONA
LINKS
pattern-avoidance: need-safety round-01
need-safety: round-01
END_LINKS
"""

PROJECT_LLM_OUTPUT = """\
ROUND
Раунд 1: партнёры обсудили границы и пришли к договорённости.
END_ROUND
LINKS
уборка-раунд-01: theme-boundaries agreement-space
agreement-space: unresolved-trust
END_LINKS
"""


def test_parse_linker_output_user():
    body, links = parse_linker_output(USER_LLM_OUTPUT, "PERSONA")
    assert "вдумчивый" in body
    assert links == {
        "pattern-avoidance": ["need-safety", "round-01"],
        "need-safety": ["round-01"],
    }


def test_parse_linker_output_project():
    body, links = parse_linker_output(PROJECT_LLM_OUTPUT, "ROUND")
    assert "Раунд 1" in body
    assert links["уборка-раунд-01"] == ["theme-boundaries", "agreement-space"]


def test_parse_linker_output_malformed_returns_empty():
    body, links = parse_linker_output("garbage with no blocks", "PERSONA")
    assert body == ""
    assert links == {}


def test_validate_links_drops_unknown_targets():
    links = {"a": ["b", "ghost"], "ghost-source": ["b"]}
    valid = validate_links(links, {"a", "b"})
    assert valid == {"a": ["b"]}


def test_validate_links_drops_self_links():
    assert validate_links({"a": ["a", "b"]}, {"a", "b"}) == {"a": ["b"]}


@pytest.mark.asyncio
async def test_link_user_wiki_calls_llm_with_catalog():
    mock_choice = MagicMock()
    mock_choice.message.content = USER_LLM_OUTPUT
    mock_response = MagicMock()
    mock_response.choices = [mock_choice]
    create = AsyncMock(return_value=mock_response)

    with patch("agents.wiki_linker.get_client") as mock_client:
        mock_client.return_value.chat.completions.create = create
        body, links = await link_user_wiki(
            catalog_text="pattern-avoidance | pattern | Avoidance | Withdraws.",
            round_filenames=["round-01"],
        )
    user_msg = create.call_args.kwargs["messages"][1]["content"]
    assert "pattern-avoidance" in user_msg
    assert "round-01" in user_msg
    assert "вдумчивый" in body
    assert "pattern-avoidance" in links


@pytest.mark.asyncio
async def test_link_project_wiki_calls_llm():
    mock_choice = MagicMock()
    mock_choice.message.content = PROJECT_LLM_OUTPUT
    mock_response = MagicMock()
    mock_response.choices = [mock_choice]
    create = AsyncMock(return_value=mock_response)

    with patch("agents.wiki_linker.get_client") as mock_client:
        mock_client.return_value.chat.completions.create = create
        body, links = await link_project_wiki(
            catalog_text="theme-boundaries | theme | Boundaries | Both need space.",
            round_number=1,
            round_filename="уборка-раунд-01",
        )
    user_msg = create.call_args.kwargs["messages"][1]["content"]
    assert "уборка-раунд-01" in user_msg
    assert "Раунд 1" in body
    assert "уборка-раунд-01" in links


@pytest.mark.asyncio
async def test_link_user_wiki_llm_failure_returns_empty():
    with patch("agents.wiki_linker.get_client") as mock_client:
        mock_client.return_value.chat.completions.create = AsyncMock(
            side_effect=RuntimeError("api down"))
        body, links = await link_user_wiki(catalog_text="x | t | T | B", round_filenames=[])
    assert body == ""
    assert links == {}


@pytest.mark.asyncio
async def test_link_project_wiki_llm_failure_returns_empty():
    with patch("agents.wiki_linker.get_client") as mock_client:
        mock_client.return_value.chat.completions.create = AsyncMock(
            side_effect=RuntimeError("api down"))
        body, links = await link_project_wiki(
            catalog_text="x | t | T | B", round_number=1, round_filename="уборка-раунд-01")
    assert body == ""
    assert links == {}


def test_validate_links_dedupes_targets():
    assert validate_links({"a": ["b", "b", "c"]}, {"a", "b", "c"}) == {"a": ["b", "c"]}
