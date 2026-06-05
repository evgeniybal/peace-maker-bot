import re
from llm import get_client, MODEL
from wiki_writer import WikiNode, safe_filename
from log import get_logger

log = get_logger("profile_summarizer")

SYSTEM = """You extract personal psychological patterns and needs from a coaching session summary.
Output ONLY the structured block below — no prose, no explanation.

Format:
NODES
{node_type}|{filename}|{title}|{comma_tags}|{confidence_0_to_1}|{self_contained_body_one_line}
END_NODES

node_type: pattern | need | value | event
filename: lowercase-kebab-case.md in the LANGUAGE OF THE SUMMARY (usually Russian),
  e.g. гипербдительность-после-травмы.md — the filename is the node's name in the
  Obsidian graph, so it must be readable in the person's language
title, tags, body: same language as the summary
confidence: 0.0–1.0 (how strongly evidenced overall)
body: one sentence, self-contained — readable by an LLM without context

You may be given a catalog of EXISTING nodes (filename | type | title | body).
If a new observation matches an existing node, REUSE its exact filename — this updates
the node: write a merged body covering old and new evidence, and raise confidence if
re-confirmed. Only invent a new filename for a genuinely new pattern.

SUBJECT IDENTITY (critical): extract ONLY facts about the Participant named in the
prompt — the owner of this summary. The summary may mention their partner or other
people; observations about ANYONE other than the Participant must be SKIPPED, never
turned into a node. A node about the partner in this person's profile is a data
corruption bug.

Extract 2–5 nodes. If nothing clear emerges, output NODES\\nEND_NODES.
"""


async def extract_profile_nodes(
    display_name: str,
    personal_summary: str,
    round_number: int,
    existing_catalog: str = "",
) -> list[WikiNode]:
    client = get_client()
    catalog_part = f"EXISTING NODES:\n{existing_catalog}\n\n" if existing_catalog else ""
    prompt = (
        f"{catalog_part}"
        f"Participant: {display_name}\n"
        f"Round: {round_number}\n"
        f"Personal coaching summary:\n{personal_summary}"
    )
    response = await client.chat.completions.create(
        model=MODEL,
        # deepseek-v4-pro is a reasoning model: it spends ~4000 tokens thinking
        # BEFORE emitting content. A small budget hits finish_reason=length with
        # EMPTY content — the wiki silently gets zero nodes.
        max_tokens=5000,
        temperature=0.2,
        messages=[
            {"role": "system", "content": SYSTEM},
            {"role": "user", "content": prompt},
        ],
    )
    text = response.choices[0].message.content or ""
    if not text:
        log.warning("empty LLM content (finish_reason=%s) — reasoning token starvation?",
                    response.choices[0].finish_reason)
    return _parse_nodes(text)


def _parse_nodes(text: str) -> list[WikiNode]:
    block = re.search(r"NODES\n(.*?)\nEND_NODES", text, re.DOTALL)
    if not block:
        return []
    nodes = []
    for line in block.group(1).strip().splitlines():
        parts = line.split("|")
        if len(parts) < 6:
            continue
        node_type, filename, title, tags_str, conf_str, body = parts[:6]
        filename = safe_filename(filename)
        if not filename:
            continue
        try:
            confidence = float(conf_str.strip())
        except ValueError:
            confidence = 0.5
        folder = _folder_for_type(node_type.strip())
        nodes.append(WikiNode(
            owner_type="user",
            owner_id="",
            folder=folder,
            filename=filename,
            title=title.strip(),
            node_type=node_type.strip(),
            tags=[t.strip() for t in tags_str.split(",") if t.strip()],
            confidence=confidence,
            body=body.strip(),
        ))
    return nodes


def _folder_for_type(node_type: str) -> str:
    # Folders are visible in the Obsidian file tree — Russian, like the content.
    # node_type stays English: it's a machine field (frontmatter, catalog).
    return {
        "pattern": "паттерны",
        "need": "потребности",
        "value": "ценности",
        "event": "события",
    }.get(node_type, "разное")
