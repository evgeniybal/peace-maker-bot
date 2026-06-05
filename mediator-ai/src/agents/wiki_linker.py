import re
from llm import get_client, MODEL
from log import get_logger

log = get_logger("wiki_linker")

USER_SYSTEM = """You organize a personal psychology wiki into a connected Obsidian graph.

You receive a catalog of the person's wiki nodes (filename | type | title | body)
and a list of session round notes (имена вида тема-раунд-NN).

Output EXACTLY this structure — no prose outside the blocks:

PERSONA
{3-6 sentence psychological portrait of the person, in Russian, grounded only in the catalog}
END_PERSONA
LINKS
{filename}: {space-separated related filenames}
END_LINKS

Rules for LINKS:
- One line per catalog node that has at least one meaningful connection.
- Targets may be other catalog nodes OR round notes (тема-раунд-NN) where the node was observed.
- Link only meaningful relations: a pattern expressing a need, a value underlying a pattern,
  an event that triggered a pattern.
- Use ONLY filenames that appear in the catalog or round list. Never invent filenames.
"""

PROJECT_SYSTEM = """You organize a couples-mediation session wiki into a connected Obsidian graph.

You receive a catalog of session wiki nodes (filename | type | title | body),
the current round number, and the current round note filename.

Output EXACTLY this structure — no prose outside the blocks:

ROUND
{3-5 sentence summary of this round, in Russian, grounded only in the catalog}
END_ROUND
LINKS
{filename}: {space-separated related filenames}
END_LINKS

Rules for LINKS:
- One line per catalog node with at least one meaningful connection.
- The current round note must link to the nodes that emerged or evolved this round.
- Agreements may link to the unresolved issues they address; themes to related themes.
- Use ONLY filenames from the catalog or the current round note filename. Never invent filenames.
"""


async def link_user_wiki(
    catalog_text: str, round_filenames: list[str]
) -> tuple[str, dict[str, list[str]]]:
    """Returns (persona_body, links_map). Empty body/map on LLM failure."""
    client = get_client()
    prompt = (
        f"CATALOG:\n{catalog_text}\n\n"
        f"ROUND NOTES: {' '.join(round_filenames) if round_filenames else '(none)'}"
    )
    try:
        response = await client.chat.completions.create(
            model=MODEL,
            # Reasoning model (deepseek-v4-pro) thinks ~4000 tokens before
            # emitting content; a small budget returns EMPTY content.
            max_tokens=5000,
            temperature=0.2,
            messages=[
                {"role": "system", "content": USER_SYSTEM},
                {"role": "user", "content": prompt},
            ],
        )
    except Exception:
        log.exception("user linker LLM call failed")
        return "", {}
    text = response.choices[0].message.content or ""
    if not text:
        log.warning("user linker: empty LLM content (finish_reason=%s)",
                    response.choices[0].finish_reason)
    return parse_linker_output(text, "PERSONA")


async def link_project_wiki(
    catalog_text: str, round_number: int, round_filename: str
) -> tuple[str, dict[str, list[str]]]:
    """Returns (round_body, links_map). Empty body/map on LLM failure."""
    client = get_client()
    prompt = (
        f"CATALOG:\n{catalog_text}\n\n"
        f"CURRENT ROUND: {round_number} (round note filename: {round_filename})"
    )
    try:
        response = await client.chat.completions.create(
            model=MODEL,
            # Reasoning model (deepseek-v4-pro) thinks ~4000 tokens before
            # emitting content; a small budget returns EMPTY content.
            max_tokens=5000,
            temperature=0.2,
            messages=[
                {"role": "system", "content": PROJECT_SYSTEM},
                {"role": "user", "content": prompt},
            ],
        )
    except Exception:
        log.exception("project linker LLM call failed")
        return "", {}
    text = response.choices[0].message.content or ""
    if not text:
        log.warning("project linker: empty LLM content (finish_reason=%s)",
                    response.choices[0].finish_reason)
    return parse_linker_output(text, "ROUND")


def parse_linker_output(text: str, hub_tag: str) -> tuple[str, dict[str, list[str]]]:
    body_match = re.search(rf"{hub_tag}\n(.*?)\nEND_{hub_tag}", text, re.DOTALL)
    body = body_match.group(1).strip() if body_match else ""
    links: dict[str, list[str]] = {}
    links_match = re.search(r"LINKS\n(.*?)\nEND_LINKS", text, re.DOTALL)
    if links_match:
        for line in links_match.group(1).strip().splitlines():
            if ":" not in line:
                continue
            source, targets = line.split(":", 1)
            target_list = [t.strip() for t in targets.split() if t.strip()]
            if source.strip() and target_list:
                links[source.strip()] = target_list
    return body, links


def validate_links(
    links: dict[str, list[str]], valid_targets: set[str]
) -> dict[str, list[str]]:
    """Deterministic guarantee: drop links to non-existent files and self-links."""
    validated: dict[str, list[str]] = {}
    for source, targets in links.items():
        if source not in valid_targets:
            log.warning("linker: dropping unknown source %r", source)
            continue
        kept = list(dict.fromkeys(t for t in targets if t in valid_targets and t != source))
        dropped = set(targets) - set(kept)
        if dropped:
            log.warning("linker: dropping invalid targets %s from %r", dropped, source)
        if kept:
            validated[source] = kept
    return validated
