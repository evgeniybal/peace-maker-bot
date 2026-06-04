import re
from llm import get_client, MODEL
from wiki_writer import WikiNode
from log import get_logger

log = get_logger("project_summarizer")

SYSTEM = """You extract shared relationship patterns, themes, and agreements from a couples mediation session report.
Output ONLY the structured block below — no prose.

Format:
NODES
{node_type}|{filename}|{title}|{comma_tags}|{confidence_0_to_1}|{self_contained_body_one_line}|{related_filenames_no_ext}
END_NODES

node_type: theme | agreement | unresolved | milestone
filename: lowercase-kebab-case.md
body: one sentence that an LLM can read in isolation without needing other context
related_filenames_no_ext: space-separated filenames (WITHOUT .md) of OTHER nodes in this batch
  that are meaningfully connected — e.g. an unresolved issue that underlies a theme,
  or a milestone that resulted from an agreement. Leave empty if no clear link.

Extract 2–4 nodes. Agreements must have confidence 1.0 only if explicitly stated in the report.
If nothing clear: output NODES\\nEND_NODES.
"""


async def extract_project_nodes(
    shared_report: str,
    name_a: str,
    name_b: str,
    round_number: int,
) -> list[WikiNode]:
    client = get_client()
    prompt = (
        f"Partners: {name_a} and {name_b}\n"
        f"Round: {round_number}\n"
        f"Shared mediation report:\n{shared_report}"
    )
    response = await client.chat.completions.create(
        model=MODEL,
        max_tokens=1000,
        temperature=0.2,
        messages=[
            {"role": "system", "content": SYSTEM},
            {"role": "user", "content": prompt},
        ],
    )
    text = response.choices[0].message.content or ""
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
        links_raw = parts[6].strip() if len(parts) >= 7 else ""
        links = [l.strip() for l in links_raw.split() if l.strip()]
        try:
            confidence = float(conf_str.strip())
        except ValueError:
            confidence = 0.5
        folder = _folder_for_type(node_type.strip())
        nodes.append(WikiNode(
            owner_type="project",
            owner_id="",
            folder=folder,
            filename=filename.strip(),
            title=title.strip(),
            node_type=node_type.strip(),
            tags=[t.strip() for t in tags_str.split(",") if t.strip()],
            confidence=confidence,
            body=body.strip(),
            links=links,
        ))
    return nodes


def _folder_for_type(node_type: str) -> str:
    return {
        "theme": "themes",
        "agreement": "agreements",
        "unresolved": "unresolved",
        "milestone": "evolution",
    }.get(node_type, "misc")
