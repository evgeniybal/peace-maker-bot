import re
from llm import get_client, MODEL
from wiki_writer import WikiNode, safe_filename
from log import get_logger

log = get_logger("project_summarizer")

SYSTEM = """You extract shared relationship patterns, themes, and agreements from a couples mediation session report.
Output ONLY the structured block below — no prose.

Format:
NODES
{node_type}|{filename}|{title}|{comma_tags}|{confidence_0_to_1}|{self_contained_body_one_line}
END_NODES

node_type: theme | agreement | unresolved | milestone
filename: lowercase-kebab-case.md in the LANGUAGE OF THE REPORT (usually Russian),
  e.g. договорённость-о-прикосновениях.md — the filename is the node's name in the
  Obsidian graph, so it must be readable in the partners' language
title, tags, body: same language as the report
body: one sentence that an LLM can read in isolation without needing other context

You may be given a catalog of EXISTING nodes (filename | type | title | body).
If a new observation matches an existing node, REUSE its exact filename — this updates
the node: write a merged body covering old and new evidence. Only invent a new filename
for a genuinely new theme. An unresolved issue that got resolved becomes an agreement
with a NEW filename (the old node stays).

The report belongs to a discussion topic (session). Prefer node bodies that
mention the topic explicitly when relevant.

Extract 2–4 nodes. Agreements must have confidence 1.0 only if explicitly stated in the report.
If nothing clear: output NODES\\nEND_NODES.
"""


async def extract_project_nodes(
    shared_report: str,
    name_a: str,
    name_b: str,
    round_number: int,
    existing_catalog: str = "",
    session_topic: str = "",
) -> list[WikiNode]:
    client = get_client()
    catalog_part = f"EXISTING NODES:\n{existing_catalog}\n\n" if existing_catalog else ""
    prompt = (
        f"{catalog_part}"
        f"Partners: {name_a} and {name_b}\n"
        f"Topic: {session_topic}\n"
        f"Round: {round_number}\n"
        f"Shared mediation report:\n{shared_report}"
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
            owner_type="project",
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
        "theme": "темы",
        "agreement": "соглашения",
        "unresolved": "нерешённое",
        "milestone": "эволюция",
    }.get(node_type, "разное")
