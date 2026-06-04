# Unified Obsidian Wiki Vault Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** One coherent per-user Obsidian vault (persona + shared sessions) with a connected graph, generated via two-pass LLM (extraction-with-memory → linker) plus deterministic link validation.

**Architecture:** mediator-ai's `/wiki/update-session` becomes two-pass: pass 1 extracts nodes while seeing a catalog of existing nodes (dedup), pass 2 is a separate "linker" LLM call that sees real filenames and writes hub nodes (`persona.md`, `round-NN.md`) and cross-links; Python code then drops any link to a non-existent file. mediator-api gains `GET /api/wiki/download` that assembles a unified vault ZIP (`persona/` + `sessions/` + generated `_index.md`), and `POST /api/wiki/rebuild` wipes wiki directories before replaying sessions. Frontend switches both download buttons to the unified endpoint.

**Tech Stack:** Python 3.12 / FastAPI / pytest (mediator-ai), .NET 8 / xUnit (mediator-api), React + TS (mediator-web).

**Spec:** `docs/superpowers/specs/2026-06-04-unified-wiki-vault-design.md`

**Test commands:**
- Python: `cd /home/yevhenbal/github/mediator/mediator-ai && .venv/bin/python -m pytest tests/ -v`
- C#: `cd /home/yevhenbal/github/mediator/mediator-api && dotnet test`
- Frontend: `cd /home/yevhenbal/github/mediator/mediator-web && npm run build`

---

### Task 1: `WikiWriter.list_catalog` + `format_catalog`

The catalog is the shared currency of both passes: a compact listing of existing nodes (`filename_no_ext | type | title | first body line`) given to the extraction LLM (dedup memory) and the linker LLM (real filenames).

**Files:**
- Modify: `mediator-ai/src/wiki_writer.py`
- Test: `mediator-ai/tests/test_wiki_writer.py`

- [ ] **Step 1: Write the failing tests**

Append to `mediator-ai/tests/test_wiki_writer.py`:

```python
from wiki_writer import format_catalog


def test_list_catalog_returns_entries(wiki, tmp_path):
    wiki.write(_make_node("user", "u1", "patterns", "pattern-avoidance.md",
                          title="Avoidance", node_type="pattern", body="Withdraws under stress."))
    wiki.write(_make_node("user", "u1", "needs", "need-safety.md",
                          title="Safety", node_type="need", body="Needs predictability."))
    catalog = wiki.list_catalog("user", "u1")
    assert len(catalog) == 2
    by_name = {e["filename_no_ext"]: e for e in catalog}
    assert by_name["pattern-avoidance"]["node_type"] == "pattern"
    assert by_name["pattern-avoidance"]["title"] == "Avoidance"
    assert by_name["pattern-avoidance"]["body_line"] == "Withdraws under stress."
    assert by_name["pattern-avoidance"]["folder"] == "patterns"


def test_list_catalog_skips_archived(wiki, tmp_path):
    wiki.write(_make_node("user", "u1", "patterns", "keep.md"))
    wiki.write(_make_node("user", "u1", "archived", "old.md"))
    names = [e["filename_no_ext"] for e in wiki.list_catalog("user", "u1")]
    assert names == ["keep"]


def test_list_catalog_empty_owner(wiki):
    assert wiki.list_catalog("user", "nobody") == []


def test_list_catalog_body_line_skips_links(wiki, tmp_path):
    node = _make_node("user", "u1", "patterns", "linked.md",
                      body="Real body.", links=["other-node"])
    wiki.write(node)
    entry = wiki.list_catalog("user", "u1")[0]
    assert entry["body_line"] == "Real body."


def test_format_catalog_renders_lines(wiki):
    wiki.write(_make_node("user", "u1", "patterns", "p1.md",
                          title="P One", node_type="pattern", body="Body one."))
    text = format_catalog(wiki.list_catalog("user", "u1"))
    assert text == "p1 | pattern | P One | Body one."
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cd /home/yevhenbal/github/mediator/mediator-ai && .venv/bin/python -m pytest tests/test_wiki_writer.py -v`
Expected: FAIL — `ImportError: cannot import name 'format_catalog'`

- [ ] **Step 3: Implement**

Add to `mediator-ai/src/wiki_writer.py` (methods inside `WikiWriter`, function at module level):

```python
    def list_catalog(self, owner_type: str, owner_id: str) -> list[dict]:
        """Compact listing of all live nodes — input for extraction memory and the linker."""
        root = "users" if owner_type == "user" else "projects"
        base = self._base / root / owner_id
        if not base.exists():
            return []
        entries = []
        for md_file in sorted(base.rglob("*.md")):
            if "archived" in md_file.parts or md_file.name == "index.md":
                continue
            lines = md_file.read_text(encoding="utf-8").splitlines()
            node_type = next((l.split(":", 1)[1].strip() for l in lines
                              if l.startswith("type:")), "")
            title, body_line = "", ""
            for i, line in enumerate(lines):
                if line.startswith("# "):
                    title = line[2:].strip()
                    body_line = next((l.strip() for l in lines[i + 1:]
                                      if l.strip() and not l.strip().startswith("[[")), "")
                    break
            rel = md_file.relative_to(base)
            entries.append({
                "filename_no_ext": md_file.stem,
                "folder": "" if str(rel.parent) == "." else str(rel.parent),
                "node_type": node_type,
                "title": title,
                "body_line": body_line,
            })
        return entries


def format_catalog(entries: list[dict]) -> str:
    return "\n".join(
        f"{e['filename_no_ext']} | {e['node_type']} | {e['title']} | {e['body_line']}"
        for e in entries
    )
```

- [ ] **Step 4: Run tests to verify they pass**

Run: `cd /home/yevhenbal/github/mediator/mediator-ai && .venv/bin/python -m pytest tests/test_wiki_writer.py -v`
Expected: ALL PASS

- [ ] **Step 5: Commit**

```bash
git add mediator-ai/src/wiki_writer.py mediator-ai/tests/test_wiki_writer.py
git commit -m "feat(wiki): add list_catalog and format_catalog for two-pass generation"
```

---

### Task 2: `WikiWriter.update_links`

The linker updates only the trailing links line of existing files — body and frontmatter untouched.

**Files:**
- Modify: `mediator-ai/src/wiki_writer.py`
- Test: `mediator-ai/tests/test_wiki_writer.py`

- [ ] **Step 1: Write the failing tests**

Append to `mediator-ai/tests/test_wiki_writer.py`:

```python
def test_update_links_appends_links(wiki, tmp_path):
    wiki.write(_make_node("user", "u1", "patterns", "node.md", body="Stable body."))
    assert wiki.update_links("user", "u1", "patterns", "node.md", ["need-safety", "round-01"])
    content = (tmp_path / "users" / "u1" / "patterns" / "node.md").read_text()
    assert "[[need-safety]] [[round-01]]" in content
    assert "Stable body." in content
    assert "first_seen:" in content


def test_update_links_replaces_old_links(wiki, tmp_path):
    wiki.write(_make_node("user", "u1", "patterns", "node.md",
                          body="Body.", links=["old-target"]))
    wiki.update_links("user", "u1", "patterns", "node.md", ["new-target"])
    content = (tmp_path / "users" / "u1" / "patterns" / "node.md").read_text()
    assert "old-target" not in content
    assert "[[new-target]]" in content


def test_update_links_empty_clears_links(wiki, tmp_path):
    wiki.write(_make_node("user", "u1", "patterns", "node.md",
                          body="Body.", links=["x"]))
    wiki.update_links("user", "u1", "patterns", "node.md", [])
    content = (tmp_path / "users" / "u1" / "patterns" / "node.md").read_text()
    assert "[[" not in content
    assert "Body." in content


def test_update_links_missing_file_returns_false(wiki):
    assert wiki.update_links("user", "u1", "patterns", "ghost.md", ["a"]) is False
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cd /home/yevhenbal/github/mediator/mediator-ai && .venv/bin/python -m pytest tests/test_wiki_writer.py -v`
Expected: FAIL — `AttributeError: 'WikiWriter' object has no attribute 'update_links'`

- [ ] **Step 3: Implement**

Add method to `WikiWriter` in `mediator-ai/src/wiki_writer.py`:

```python
    def update_links(self, owner_type: str, owner_id: str,
                     folder: str, filename: str, links: list[str]) -> bool:
        """Rewrite only the trailing wikilinks line; frontmatter and body untouched."""
        root = "users" if owner_type == "user" else "projects"
        path = self._base / root / owner_id / folder / filename
        if not path.exists():
            return False
        lines = path.read_text(encoding="utf-8").splitlines()
        while lines and (not lines[-1].strip() or lines[-1].strip().startswith("[[")):
            lines.pop()
        content = "\n".join(lines) + "\n"
        if links:
            content += " ".join(f"[[{l}]]" for l in links) + "\n"
        path.write_text(content, encoding="utf-8")
        return True
```

- [ ] **Step 4: Run tests to verify they pass**

Run: `cd /home/yevhenbal/github/mediator/mediator-ai && .venv/bin/python -m pytest tests/test_wiki_writer.py -v`
Expected: ALL PASS

- [ ] **Step 5: Commit**

```bash
git add mediator-ai/src/wiki_writer.py mediator-ai/tests/test_wiki_writer.py
git commit -m "feat(wiki): add update_links for linker pass"
```

---

### Task 3: Extraction with memory (both summarizers)

Pass an existing-node catalog into the extraction prompt so the LLM reuses filenames instead of creating near-duplicates. Remove the unreliable 7th `related_filenames` field — linking moves entirely to pass 2.

**Files:**
- Modify: `mediator-ai/src/agents/profile_summarizer.py`
- Modify: `mediator-ai/src/agents/project_summarizer.py`
- Test: `mediator-ai/tests/test_profile_summarizer.py`
- Test: `mediator-ai/tests/test_project_summarizer.py`

- [ ] **Step 1: Write the failing tests**

Append to `mediator-ai/tests/test_profile_summarizer.py`:

```python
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
```

Append to `mediator-ai/tests/test_project_summarizer.py` (imports at top of that file already include `extract_project_nodes` and `_parse_nodes`; if `AsyncMock/patch/MagicMock` are missing, add `from unittest.mock import AsyncMock, patch, MagicMock`):

```python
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
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cd /home/yevhenbal/github/mediator/mediator-ai && .venv/bin/python -m pytest tests/test_profile_summarizer.py tests/test_project_summarizer.py -v`
Expected: FAIL — unexpected keyword `existing_catalog`; links == ['stray-link'] != []

- [ ] **Step 3: Implement profile_summarizer**

In `mediator-ai/src/agents/profile_summarizer.py`, replace `SYSTEM` with:

```python
SYSTEM = """You extract personal psychological patterns and needs from a coaching session summary.
Output ONLY the structured block below — no prose, no explanation.

Format:
NODES
{node_type}|{filename}|{title}|{comma_tags}|{confidence_0_to_1}|{self_contained_body_one_line}
END_NODES

node_type: pattern | need | value | event
filename: lowercase-kebab-case.md
confidence: 0.0–1.0 (how strongly evidenced overall)
body: one sentence, self-contained — readable by an LLM without context

You may be given a catalog of EXISTING nodes (filename | type | title | body).
If a new observation matches an existing node, REUSE its exact filename — this updates
the node: write a merged body covering old and new evidence, and raise confidence if
re-confirmed. Only invent a new filename for a genuinely new pattern.

Extract 2–5 nodes. If nothing clear emerges, output NODES\\nEND_NODES.
"""
```

Replace `extract_profile_nodes` signature and prompt:

```python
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
```

(rest of the function unchanged)

In `_parse_nodes`, replace the link-parsing lines:

```python
        node_type, filename, title, tags_str, conf_str, body = parts[:6]
```

and remove `links_raw` / `links` computation; in the `WikiNode(...)` constructor pass `links=[]` (or drop the `links=` argument — the dataclass default is `[]`).

- [ ] **Step 4: Implement project_summarizer (same shape)**

In `mediator-ai/src/agents/project_summarizer.py`, replace `SYSTEM` with:

```python
SYSTEM = """You extract shared relationship patterns, themes, and agreements from a couples mediation session report.
Output ONLY the structured block below — no prose.

Format:
NODES
{node_type}|{filename}|{title}|{comma_tags}|{confidence_0_to_1}|{self_contained_body_one_line}
END_NODES

node_type: theme | agreement | unresolved | milestone
filename: lowercase-kebab-case.md
body: one sentence that an LLM can read in isolation without needing other context

You may be given a catalog of EXISTING nodes (filename | type | title | body).
If a new observation matches an existing node, REUSE its exact filename — this updates
the node: write a merged body covering old and new evidence. Only invent a new filename
for a genuinely new theme. An unresolved issue that got resolved becomes an agreement
with a NEW filename (the old node stays).

Extract 2–4 nodes. Agreements must have confidence 1.0 only if explicitly stated in the report.
If nothing clear: output NODES\\nEND_NODES.
"""
```

Replace `extract_project_nodes` signature and prompt:

```python
async def extract_project_nodes(
    shared_report: str,
    name_a: str,
    name_b: str,
    round_number: int,
    existing_catalog: str = "",
) -> list[WikiNode]:
    client = get_client()
    catalog_part = f"EXISTING NODES:\n{existing_catalog}\n\n" if existing_catalog else ""
    prompt = (
        f"{catalog_part}"
        f"Partners: {name_a} and {name_b}\n"
        f"Round: {round_number}\n"
        f"Shared mediation report:\n{shared_report}"
    )
```

Apply the same `_parse_nodes` change (drop 7th-field link parsing, `links=[]`).

- [ ] **Step 5: Run tests to verify they pass**

Run: `cd /home/yevhenbal/github/mediator/mediator-ai && .venv/bin/python -m pytest tests/test_profile_summarizer.py tests/test_project_summarizer.py -v`
Expected: ALL PASS

- [ ] **Step 6: Commit**

```bash
git add mediator-ai/src/agents/profile_summarizer.py mediator-ai/src/agents/project_summarizer.py \
        mediator-ai/tests/test_profile_summarizer.py mediator-ai/tests/test_project_summarizer.py
git commit -m "feat(wiki): extraction pass sees existing-node catalog; drop unreliable inline links"
```

---

### Task 4: Linker agent (`wiki_linker.py`)

Pass 2: a dedicated LLM call that sees real filenames, produces a hub body (persona portrait or round summary) and a links map. Plus deterministic validation that drops unknown targets.

**Files:**
- Create: `mediator-ai/src/agents/wiki_linker.py`
- Test: `mediator-ai/tests/test_wiki_linker.py`

- [ ] **Step 1: Write the failing tests**

Create `mediator-ai/tests/test_wiki_linker.py`:

```python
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
round-01: theme-boundaries agreement-space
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
    assert links["round-01"] == ["theme-boundaries", "agreement-space"]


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
        )
    assert "Раунд 1" in body
    assert "round-01" in links
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cd /home/yevhenbal/github/mediator/mediator-ai && .venv/bin/python -m pytest tests/test_wiki_linker.py -v`
Expected: FAIL — `ModuleNotFoundError: No module named 'agents.wiki_linker'`

- [ ] **Step 3: Implement**

Create `mediator-ai/src/agents/wiki_linker.py`:

```python
import re
from llm import get_client, MODEL
from log import get_logger

log = get_logger("wiki_linker")

USER_SYSTEM = """You organize a personal psychology wiki into a connected Obsidian graph.

You receive a catalog of the person's wiki nodes (filename | type | title | body)
and a list of session round notes (round-01, round-02, ...).

Output EXACTLY this structure — no prose outside the blocks:

PERSONA
{3-6 sentence psychological portrait of the person, in Russian, grounded only in the catalog}
END_PERSONA
LINKS
{filename}: {space-separated related filenames}
END_LINKS

Rules for LINKS:
- One line per catalog node that has at least one meaningful connection.
- Targets may be other catalog nodes OR round notes (round-NN) where the node was observed.
- Link only meaningful relations: a pattern expressing a need, a value underlying a pattern,
  an event that triggered a pattern.
- Use ONLY filenames that appear in the catalog or round list. Never invent filenames.
"""

PROJECT_SYSTEM = """You organize a couples-mediation session wiki into a connected Obsidian graph.

You receive a catalog of session wiki nodes (filename | type | title | body)
and the current round number.

Output EXACTLY this structure — no prose outside the blocks:

ROUND
{3-5 sentence summary of this round, in Russian, grounded only in the catalog}
END_ROUND
LINKS
{filename}: {space-separated related filenames}
END_LINKS

Rules for LINKS:
- One line per catalog node with at least one meaningful connection.
- The current round note (round-NN) must link to the nodes that emerged or evolved this round.
- Agreements may link to the unresolved issues they address; themes to related themes.
- Use ONLY filenames from the catalog. Never invent filenames.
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
    response = await client.chat.completions.create(
        model=MODEL,
        max_tokens=1500,
        temperature=0.2,
        messages=[
            {"role": "system", "content": USER_SYSTEM},
            {"role": "user", "content": prompt},
        ],
    )
    return parse_linker_output(response.choices[0].message.content or "", "PERSONA")


async def link_project_wiki(
    catalog_text: str, round_number: int
) -> tuple[str, dict[str, list[str]]]:
    """Returns (round_body, links_map). Empty body/map on LLM failure."""
    client = get_client()
    prompt = (
        f"CATALOG:\n{catalog_text}\n\n"
        f"CURRENT ROUND: {round_number} (round note filename: round-{round_number:02d})"
    )
    response = await client.chat.completions.create(
        model=MODEL,
        max_tokens=1500,
        temperature=0.2,
        messages=[
            {"role": "system", "content": PROJECT_SYSTEM},
            {"role": "user", "content": prompt},
        ],
    )
    return parse_linker_output(response.choices[0].message.content or "", "ROUND")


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
        kept = [t for t in targets if t in valid_targets and t != source]
        dropped = set(targets) - set(kept)
        if dropped:
            log.warning("linker: dropping invalid targets %s from %r", dropped, source)
        if kept:
            validated[source] = kept
    return validated
```

- [ ] **Step 4: Run tests to verify they pass**

Run: `cd /home/yevhenbal/github/mediator/mediator-ai && .venv/bin/python -m pytest tests/test_wiki_linker.py -v`
Expected: ALL PASS

- [ ] **Step 5: Commit**

```bash
git add mediator-ai/src/agents/wiki_linker.py mediator-ai/tests/test_wiki_linker.py
git commit -m "feat(wiki): linker agent — hub bodies, links map, deterministic validation"
```

---

### Task 5: Two-pass `/wiki/update-session` + persona-first `/wiki/context`

Rewire the endpoint: catalog → extraction → write → linker → validated links + hubs. Request/response schemas unchanged (C# call site untouched).

**Files:**
- Modify: `mediator-ai/src/api.py`
- Test: `mediator-ai/tests/test_wiki_update.py`

- [ ] **Step 1: Write the failing test**

Append to `mediator-ai/tests/test_wiki_update.py`:

```python
def test_wiki_update_two_pass_writes_hubs_and_links(tmp_path):
    os.environ["WIKI_BASE_PATH"] = str(tmp_path)
    import api as api_module
    api_module.WIKI_BASE_PATH = str(tmp_path)
    from fastapi.testclient import TestClient
    from wiki_writer import WikiNode

    client = TestClient(api_module.app)

    def make_node(owner_type, folder, filename, node_type):
        return WikiNode(owner_type=owner_type, owner_id="", folder=folder,
                        filename=filename, title=filename, node_type=node_type,
                        tags=[], confidence=0.8, body="Body.")

    profile_nodes = [make_node("user", "patterns", "pattern-avoidance.md", "pattern")]
    project_nodes = [make_node("project", "themes", "theme-boundaries.md", "theme")]

    with patch.object(api_module, "extract_profile_nodes",
                      new=AsyncMock(return_value=profile_nodes)), \
         patch.object(api_module, "extract_project_nodes",
                      new=AsyncMock(return_value=project_nodes)), \
         patch.object(api_module, "link_user_wiki",
                      new=AsyncMock(return_value=(
                          "Портрет Алекса.", {"pattern-avoidance": ["round-01"]}))), \
         patch.object(api_module, "link_project_wiki",
                      new=AsyncMock(return_value=(
                          "Итог раунда.", {"round-01": ["theme-boundaries"]}))):
        response = client.post("/wiki/update-session", json={
            "relationship_id": "rel-1",
            "round_number": 1,
            "participants": [
                {"user_id": "user-a", "display_name": "Alex", "personal_summary": "S."},
            ],
            "shared_report": "Shared report text.",
            "name_a": "Alex", "name_b": "Sam",
        })
    assert response.status_code == 200

    persona = (tmp_path / "users" / "user-a" / "persona.md").read_text()
    assert "Портрет Алекса." in persona
    assert "[[pattern-avoidance]]" in persona

    pattern = (tmp_path / "users" / "user-a" / "patterns" / "pattern-avoidance.md").read_text()
    assert "[[round-01]]" in pattern

    round_hub = (tmp_path / "projects" / "rel-1" / "rounds" / "round-01.md").read_text()
    assert "Итог раунда." in round_hub
    assert "[[theme-boundaries]]" in round_hub


def test_wiki_update_invalid_links_dropped(tmp_path):
    os.environ["WIKI_BASE_PATH"] = str(tmp_path)
    import api as api_module
    api_module.WIKI_BASE_PATH = str(tmp_path)
    from fastapi.testclient import TestClient
    from wiki_writer import WikiNode

    client = TestClient(api_module.app)
    node = WikiNode(owner_type="user", owner_id="", folder="patterns",
                    filename="pattern-x.md", title="X", node_type="pattern",
                    tags=[], confidence=0.8, body="Body.")

    with patch.object(api_module, "extract_profile_nodes",
                      new=AsyncMock(return_value=[node])), \
         patch.object(api_module, "extract_project_nodes",
                      new=AsyncMock(return_value=[])), \
         patch.object(api_module, "link_user_wiki",
                      new=AsyncMock(return_value=(
                          "Портрет.", {"pattern-x": ["ghost-node"]}))), \
         patch.object(api_module, "link_project_wiki",
                      new=AsyncMock(return_value=("", {}))):
        response = client.post("/wiki/update-session", json={
            "relationship_id": "rel-2", "round_number": 1,
            "participants": [
                {"user_id": "user-c", "display_name": "C", "personal_summary": "S."}],
            "shared_report": "R.", "name_a": "C", "name_b": "D",
        })
    assert response.status_code == 200
    pattern = (tmp_path / "users" / "user-c" / "patterns" / "pattern-x.md").read_text()
    assert "ghost-node" not in pattern


def test_wiki_context_persona_first(tmp_path):
    os.environ["WIKI_BASE_PATH"] = str(tmp_path)
    import api as api_module
    api_module.WIKI_BASE_PATH = str(tmp_path)
    from fastapi.testclient import TestClient
    from wiki_writer import WikiWriter, WikiNode

    writer = WikiWriter(str(tmp_path))
    writer.write(WikiNode(owner_type="user", owner_id="u9", folder="patterns",
                          filename="aaa-pattern.md", title="AAA", node_type="pattern",
                          tags=[], confidence=0.8, body="Pattern body."))
    writer.write(WikiNode(owner_type="user", owner_id="u9", folder="",
                          filename="persona.md", title="U9", node_type="persona",
                          tags=[], confidence=1.0, body="Persona portrait."))

    client = TestClient(api_module.app)
    response = client.post("/wiki/context", json={"user_id": "u9", "relationship_id": ""})
    ctx = response.json()["wiki_context"]
    assert ctx.index("Persona portrait.") < ctx.index("Pattern body.")
```

Note: the existing test `test_wiki_update_session_returns_200` asserts `nodes_written == 1`; the new flow still writes exactly the round hub when both extractors return `[]`, so it keeps passing — but it does NOT patch the linkers. Update that test's inner `with` block to also patch the linkers:

```python
        with patch.object(api_module, "extract_profile_nodes", new=AsyncMock(return_value=[])), \
             patch.object(api_module, "extract_project_nodes", new=AsyncMock(return_value=[])), \
             patch.object(api_module, "link_user_wiki", new=AsyncMock(return_value=("", {}))), \
             patch.object(api_module, "link_project_wiki", new=AsyncMock(return_value=("", {}))):
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cd /home/yevhenbal/github/mediator/mediator-ai && .venv/bin/python -m pytest tests/test_wiki_update.py -v`
Expected: FAIL — `AttributeError: <module 'api'> does not have the attribute 'link_user_wiki'`

- [ ] **Step 3: Implement**

In `mediator-ai/src/api.py`:

Add imports (near the existing summarizer imports):

```python
from agents.wiki_linker import link_user_wiki, link_project_wiki, validate_links
from wiki_writer import format_catalog
```

(`WikiWriter, WikiNode` are already imported.)

Replace the body of `wiki_update_session` with:

```python
@app.post("/wiki/update-session")
async def wiki_update_session(req: WikiUpdateRequest):
    writer = WikiWriter(WIKI_BASE_PATH)
    total_written = 0
    round_filename = f"round-{req.round_number:02d}"

    # ---- PROJECT: pass 1 — extraction with memory ----
    project_catalog = writer.list_catalog("project", req.relationship_id)
    project_nodes = await extract_project_nodes(
        shared_report=req.shared_report,
        name_a=req.name_a,
        name_b=req.name_b,
        round_number=req.round_number,
        existing_catalog=format_catalog(project_catalog),
    )
    for node in project_nodes:
        node.owner_id = req.relationship_id
        writer.write(node)
    total_written += len(project_nodes)

    # Round hub placeholder (body refined by the linker below).
    round_node = WikiNode(
        owner_type="project",
        owner_id=req.relationship_id,
        folder="rounds",
        filename=f"{round_filename}.md",
        title=f"Round {req.round_number}",
        node_type="round",
        tags=["round", f"round-{req.round_number}"],
        confidence=1.0,
        body=req.shared_report[:500],
    )
    writer.write(round_node)
    total_written += 1
    archive_low_confidence(writer, "project", req.relationship_id)

    # ---- PROJECT: pass 2 — linker ----
    project_catalog = writer.list_catalog("project", req.relationship_id)
    project_valid = {e["filename_no_ext"] for e in project_catalog}
    project_folders = {e["filename_no_ext"]: e["folder"] for e in project_catalog}
    try:
        round_body, project_links = await link_project_wiki(
            format_catalog(project_catalog), req.round_number)
        project_links = validate_links(project_links, project_valid)
        if round_body:
            round_node.body = round_body
            round_node.links = project_links.pop(round_filename, [])
            writer.write(round_node)
        for source, targets in project_links.items():
            writer.update_links("project", req.relationship_id,
                                project_folders[source], f"{source}.md", targets)
    except Exception:
        log.exception("project linker failed for rel=%s — links skipped", req.relationship_id)

    project_round_stems = sorted(
        e["filename_no_ext"] for e in writer.list_catalog("project", req.relationship_id)
        if e["folder"] == "rounds"
    )

    # ---- USERS: per participant, pass 1 + pass 2 ----
    for participant in req.participants:
        user_catalog = writer.list_catalog("user", participant.user_id)
        nodes = await extract_profile_nodes(
            display_name=participant.display_name,
            personal_summary=participant.personal_summary,
            round_number=req.round_number,
            existing_catalog=format_catalog(user_catalog),
        )
        for node in nodes:
            node.owner_id = participant.user_id
            writer.write(node)
        total_written += len(nodes)
        archive_low_confidence(writer, "user", participant.user_id)

        user_catalog = writer.list_catalog("user", participant.user_id)
        leaf_stems = [e["filename_no_ext"] for e in user_catalog
                      if e["filename_no_ext"] != "persona"]
        user_folders = {e["filename_no_ext"]: e["folder"] for e in user_catalog}
        # Personal nodes may also link to shared round hubs (cross-level, personal side only).
        user_valid = set(leaf_stems) | set(project_round_stems)
        try:
            persona_body, user_links = await link_user_wiki(
                format_catalog([e for e in user_catalog
                                if e["filename_no_ext"] != "persona"]),
                project_round_stems,
            )
            user_links = validate_links(user_links, user_valid)
            if persona_body:
                writer.write(WikiNode(
                    owner_type="user",
                    owner_id=participant.user_id,
                    folder="",
                    filename="persona.md",
                    title=participant.display_name,
                    node_type="persona",
                    tags=["persona"],
                    confidence=1.0,
                    body=persona_body,
                    links=leaf_stems,
                ))
                total_written += 1
            for source, targets in user_links.items():
                if source not in user_folders:
                    continue
                writer.update_links("user", participant.user_id,
                                    user_folders[source], f"{source}.md", targets)
        except Exception:
            log.exception("user linker failed for user=%s — links skipped", participant.user_id)

    log.info("wiki_update_session: rel=%s round=%d nodes_written=%d",
             req.relationship_id, req.round_number, total_written)
    return {"nodes_written": total_written}
```

In `wiki_context`, replace the profile lines with persona-first ordering:

```python
    profile_nodes = writer.read_all("user", req.user_id)
    persona_nodes = [n for n in profile_nodes if n["path"].endswith("/persona.md")]
    other_nodes = [n for n in profile_nodes if not n["path"].endswith("/persona.md")]
    wiki_context_str = _format_nodes_for_llm(persona_nodes + other_nodes)
```

- [ ] **Step 4: Run the full Python suite**

Run: `cd /home/yevhenbal/github/mediator/mediator-ai && .venv/bin/python -m pytest tests/ -v`
Expected: ALL PASS (including untouched suites)

- [ ] **Step 5: Commit**

```bash
git add mediator-ai/src/api.py mediator-ai/tests/test_wiki_update.py
git commit -m "feat(wiki): two-pass update-session (extract→link→validate), persona-first context"
```

---

### Task 6: C# `WikiVaultBuilder` + `GET /api/wiki/download`

Unified vault ZIP assembled at download time: `users/{userId}` → `persona/`, `projects/{relId}` → `sessions/`, deterministic `_index.md` at root. Zip logic lives in a static helper so it's unit-testable without HTTP.

**Files:**
- Create: `mediator-api/src/Mediator.Api/Services/WikiVaultBuilder.cs`
- Modify: `mediator-api/src/Mediator.Api/Controllers/WikiController.cs`
- Test: `mediator-api/tests/Mediator.Api.Tests/WikiVaultBuilderTests.cs`

- [ ] **Step 1: Write the failing tests**

Create `mediator-api/tests/Mediator.Api.Tests/WikiVaultBuilderTests.cs`:

```csharp
using System.IO.Compression;
using Mediator.Api.Services;

namespace Mediator.Api.Tests;

public class WikiVaultBuilderTests : IDisposable
{
    private readonly string _root;

    public WikiVaultBuilderTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"vault-test-{Guid.NewGuid()}");
        Directory.CreateDirectory(_root);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string MakeDir(string name, params (string relPath, string content)[] files)
    {
        var dir = Path.Combine(_root, name);
        foreach (var (relPath, content) in files)
        {
            var full = Path.Combine(dir, relPath);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }
        return dir;
    }

    private static List<string> EntryNames(MemoryStream ms)
    {
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: true);
        return zip.Entries.Select(e => e.FullName).ToList();
    }

    private static string ReadEntry(MemoryStream ms, string name)
    {
        ms.Position = 0;
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: true);
        using var reader = new StreamReader(zip.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    [Fact]
    public void Build_MapsPersonaAndSessions()
    {
        var persona = MakeDir("user-1", ("persona.md", "p"), ("patterns/x.md", "x"));
        var sessions = MakeDir("rel-1", ("rounds/round-01.md", "r"), ("themes/t.md", "t"));
        using var ms = WikiVaultBuilder.Build(persona, sessions);
        var names = EntryNames(ms);
        Assert.Contains("persona/persona.md", names);
        Assert.Contains("persona/patterns/x.md", names);
        Assert.Contains("sessions/rounds/round-01.md", names);
        Assert.Contains("sessions/themes/t.md", names);
        Assert.Contains("_index.md", names);
    }

    [Fact]
    public void Build_IndexLinksPersonaAndRounds()
    {
        var persona = MakeDir("user-2", ("persona.md", "p"));
        var sessions = MakeDir("rel-2",
            ("rounds/round-01.md", "r1"), ("rounds/round-02.md", "r2"));
        using var ms = WikiVaultBuilder.Build(persona, sessions);
        var index = ReadEntry(ms, "_index.md");
        Assert.Contains("[[persona]]", index);
        Assert.Contains("[[round-01]]", index);
        Assert.Contains("[[round-02]]", index);
    }

    [Fact]
    public void Build_ExcludesArchived()
    {
        var persona = MakeDir("user-3", ("patterns/keep.md", "k"), ("archived/old.md", "o"));
        using var ms = WikiVaultBuilder.Build(persona, null);
        var names = EntryNames(ms);
        Assert.Contains("persona/patterns/keep.md", names);
        Assert.DoesNotContain(names, n => n.Contains("archived"));
    }

    [Fact]
    public void Build_PersonaOnly_NoSessionsEntries()
    {
        var persona = MakeDir("user-4", ("persona.md", "p"));
        using var ms = WikiVaultBuilder.Build(persona, null);
        var names = EntryNames(ms);
        Assert.DoesNotContain(names, n => n.StartsWith("sessions/"));
        Assert.Contains("_index.md", names);
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cd /home/yevhenbal/github/mediator/mediator-api && dotnet test --filter WikiVaultBuilderTests 2>&1 | tail -5`
Expected: BUILD FAIL — `WikiVaultBuilder` does not exist

- [ ] **Step 3: Implement the builder**

Create `mediator-api/src/Mediator.Api/Services/WikiVaultBuilder.cs`:

```csharp
using System.IO.Compression;
using System.Text;

namespace Mediator.Api.Services;

/// <summary>
/// Assembles the unified Obsidian vault ZIP: persona/ (the downloader's own wiki),
/// sessions/ (the shared project wiki), and a deterministic _index.md root node.
/// </summary>
public static class WikiVaultBuilder
{
    public static MemoryStream Build(string? personaDir, string? sessionsDir)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var roundNames = new List<string>();
            if (sessionsDir is not null)
                AddDirectory(zip, sessionsDir, "sessions", roundNames);
            if (personaDir is not null)
                AddDirectory(zip, personaDir, "persona", null);

            var index = new StringBuilder("# Вики\n\n");
            if (personaDir is not null)
                index.AppendLine("[[persona]]");
            foreach (var round in roundNames.OrderBy(r => r, StringComparer.Ordinal))
                index.AppendLine($"[[{round}]]");

            var entry = zip.CreateEntry("_index.md");
            using var writer = new StreamWriter(entry.Open());
            writer.Write(index.ToString());
        }
        ms.Position = 0;
        return ms;
    }

    private static void AddDirectory(
        ZipArchive zip, string sourceDir, string prefix, List<string>? roundNames)
    {
        foreach (var file in Directory.EnumerateFiles(sourceDir, "*.md", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(sourceDir, file).Replace('\\', '/');
            if (rel.StartsWith("archived/") || rel.Contains("/archived/"))
                continue;
            zip.CreateEntryFromFile(file, $"{prefix}/{rel}");
            if (roundNames is not null && rel.StartsWith("rounds/"))
                roundNames.Add(Path.GetFileNameWithoutExtension(rel));
        }
    }
}
```

- [ ] **Step 4: Run tests to verify they pass**

Run: `cd /home/yevhenbal/github/mediator/mediator-api && dotnet test --filter WikiVaultBuilderTests 2>&1 | tail -5`
Expected: ALL PASS

- [ ] **Step 5: Add the endpoint**

In `mediator-api/src/Mediator.Api/Controllers/WikiController.cs`, add after `DownloadProfileWiki`:

```csharp
    // GET /api/wiki/download — unified vault: my persona + our shared sessions.
    [HttpGet("download")]
    public async Task<IActionResult> DownloadUnifiedVault()
    {
        var personaDir = Path.Combine(_wikiBasePath, "users", UserId.ToString());
        var hasPersona = Directory.Exists(personaDir);

        string? sessionsDir = null;
        var rel = await _relationships.GetActiveAsync(UserId);
        if (rel is not null)
        {
            var dir = Path.Combine(_wikiBasePath, "projects", rel.Id.ToString());
            if (Directory.Exists(dir)) sessionsDir = dir;
        }

        if (!hasPersona && sessionsDir is null)
            return NotFound(new { error = "No wiki yet — complete a session first." });

        var ms = WikiVaultBuilder.Build(hasPersona ? personaDir : null, sessionsDir);
        return File(ms, "application/zip", "my-wiki.zip");
    }
```

- [ ] **Step 6: Run the full C# suite**

Run: `cd /home/yevhenbal/github/mediator/mediator-api && dotnet test 2>&1 | tail -5`
Expected: ALL PASS

- [ ] **Step 7: Commit**

```bash
git add mediator-api/src/Mediator.Api/Services/WikiVaultBuilder.cs \
        mediator-api/src/Mediator.Api/Controllers/WikiController.cs \
        mediator-api/tests/Mediator.Api.Tests/WikiVaultBuilderTests.cs
git commit -m "feat(api): unified vault download — persona/ + sessions/ + _index.md"
```

---

### Task 7: Rebuild wipes wiki directories first

Stale near-duplicates from the old single-pass pipeline must not survive a rebuild. Wipe the downloader's own user dir and the project dirs, then replay sessions in round order (already ordered by `RoundNumber` — pass-1 memory accumulates correctly).

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Controllers/WikiController.cs` (the `Rebuild` method)

- [ ] **Step 1: Add the wipe**

In `Rebuild`, right after the `if (sessions.Count == 0) return ...;` guard, insert:

```csharp
        // Wipe before replay so stale nodes from the old pipeline don't survive.
        // Only after confirming there are sessions to replay.
        var ownUserDir = Path.Combine(_wikiBasePath, "users", UserId.ToString());
        if (Directory.Exists(ownUserDir))
            Directory.Delete(ownUserDir, recursive: true);
        foreach (var relId in sessions.Select(s => s.RelationshipId!.Value).Distinct())
        {
            var projDir = Path.Combine(_wikiBasePath, "projects", relId.ToString());
            if (Directory.Exists(projDir))
                Directory.Delete(projDir, recursive: true);
        }
        _log.LogInformation("wiki rebuild: wiped user {UserId} and {Count} project dir(s)",
            UserId, sessions.Select(s => s.RelationshipId).Distinct().Count());
```

Note: only the caller's own `users/{id}` dir is wiped (partner persona files are regenerated by the replay anyway, since `update-session` writes nodes for both participants — pass-1 memory dedupes the partner's side too, just incrementally rather than from scratch).

- [ ] **Step 2: Build and run C# tests**

Run: `cd /home/yevhenbal/github/mediator/mediator-api && dotnet test 2>&1 | tail -5`
Expected: BUILD OK, ALL PASS

- [ ] **Step 3: Commit**

```bash
git add mediator-api/src/Mediator.Api/Controllers/WikiController.cs
git commit -m "feat(api): wiki rebuild wipes directories before replay"
```

---

### Task 8: Frontend — single unified download button

Both pages download the same unified vault. Old endpoints remain server-side but the UI stops using them.

**Files:**
- Modify: `mediator-web/src/api/client.ts`
- Modify: `mediator-web/src/pages/ProfilePage.tsx`
- Modify: `mediator-web/src/pages/ProjectPage.tsx`

- [ ] **Step 1: Add client method**

In `mediator-web/src/api/client.ts`, in the `// Wiki` section, add:

```typescript
  downloadWiki: () => `${BASE}/api/wiki/download`,
```

(Keep `downloadProfileWiki`/`downloadProjectWiki` — other code may still import them; remove only if unused after this task.)

- [ ] **Step 2: Update ProjectPage**

In `mediator-web/src/pages/ProjectPage.tsx`, in `handleDownload`, change the fetch target and filename:

```typescript
    const res = await fetch(api.downloadWiki(), {
```

and

```typescript
    a.download = 'my-wiki.zip'
```

Update the 404 message to match the unified semantics:

```typescript
    if (res.status === 404) { setWikiMsg('Вики появится после первого синтеза'); return }
```

- [ ] **Step 3: Update ProfilePage**

In `mediator-web/src/pages/ProfilePage.tsx`, find the wiki download handler (it fetches `api.downloadProfileWiki()` with an Authorization header) and apply the same three changes: fetch `api.downloadWiki()`, download name `my-wiki.zip`, 404 message `'Вики появится после первого синтеза'` (keep the existing Authorization-header logic untouched).

- [ ] **Step 4: Check for stale imports and build**

Run: `cd /home/yevhenbal/github/mediator/mediator-web && grep -rn "downloadProfileWiki\|downloadProjectWiki" src/ ; npm run build`
Expected: if grep shows no remaining usages, delete both methods from `client.ts` and rebuild; build SUCCEEDS either way.

- [ ] **Step 5: Commit**

```bash
git add mediator-web/src/api/client.ts mediator-web/src/pages/ProfilePage.tsx mediator-web/src/pages/ProjectPage.tsx
git commit -m "feat(web): single unified wiki download (my-wiki.zip)"
```

---

### Task 9: Full verification

- [ ] **Step 1: Run all three suites**

```bash
cd /home/yevhenbal/github/mediator/mediator-ai && .venv/bin/python -m pytest tests/ -q
cd /home/yevhenbal/github/mediator/mediator-api && dotnet test 2>&1 | tail -3
cd /home/yevhenbal/github/mediator/mediator-web && npm run build 2>&1 | tail -3
```

Expected: Python all pass, .NET all pass, web build succeeds.

- [ ] **Step 2: Manual smoke notes for deployment**

After deploy:
1. `POST /api/wiki/rebuild` (button «Пересоздать вики из базы») — wipes and regenerates with two-pass pipeline.
2. Download via «Скачать вики» — single `my-wiki.zip`.
3. Open in Obsidian: `_index.md` → `persona` → patterns → rounds → themes should form one connected graph.
