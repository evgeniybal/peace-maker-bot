import re
from llm import get_client, MODEL
from wiki_writer import WikiNode
from log import get_logger

log = get_logger("profile_summarizer")

SYSTEM = """You extract personal psychological patterns and needs from a coaching session summary.
Output ONLY the structured block below — no prose, no explanation.

Format:
NODES
{node_type}|{filename}|{title}|{comma_tags}|{confidence_0_to_1}|{self_contained_body_one_line}|{related_filenames_no_ext}
END_NODES

node_type: pattern | need | value | event
filename: lowercase-kebab-case.md
confidence: 0.0–1.0 (how strongly evidenced from this session alone)
body: one sentence, self-contained — readable by an LLM without context
related_filenames_no_ext: space-separated filenames (WITHOUT .md) of OTHER nodes in this batch
  that are meaningfully connected — e.g. a pattern that expresses a need, or a value that
  underlies a pattern. Leave empty if no clear link.

Extract 2–5 nodes. If nothing clear emerges, output NODES\\nEND_NODES.
"""


async def extract_profile_nodes(
    display_name: str,
    personal_summary: str,
    round_number: int,
) -> list[WikiNode]:
    client = get_client()
    prompt = (
        f"Participant: {display_name}\n"
        f"Round: {round_number}\n"
        f"Personal coaching summary:\n{personal_summary}"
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
            owner_type="user",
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
        "pattern": "patterns",
        "need": "needs",
        "value": "values",
        "event": "events",
    }.get(node_type, "misc")
