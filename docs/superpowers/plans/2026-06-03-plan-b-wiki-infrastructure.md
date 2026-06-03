# Wiki Infrastructure & AI Context Implementation Plan (Plan B of 3)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add wiki generation to `mediator-ai` — after each completed session, write User Profile Wiki and Project History Wiki as Obsidian `.md` files, then inject them into the CoachAgent context for new sessions.

**Architecture:** New `POST /wiki/update-session` endpoint in mediator-ai. Two summarizer agents produce Obsidian-formatted nodes. WikiWriter creates/updates `.md` files on the shared volume. WikiMaintenance runs dedup/cleanup. CoachAgent gains optional `wiki_context` and `history_context` parameters. mediator-api calls the new endpoint after `ReportsReady`.

**Tech Stack:** Python, FastAPI, existing OpenAI client, pytest, Docker volume (shared between mediator-api and mediator-ai)

**Depends on:** Plan A (needs `RelationshipId` and `UserId` in session data from mediator-api)

---

### Task 1: Docker volume for wiki files

**Files:**
- Modify: `docker-compose.yml`
- Modify: `docker-compose.coolify.yml`

- [ ] Add `wiki_data` volume to `docker-compose.yml`. The volume is mounted in both `mediator-api` and `mediator-ai`:

```yaml
services:
  mediator-api:
    # ... existing config ...
    volumes:
      - wiki_data:/data/wikis

  mediator-ai:
    # ... existing config ...
    volumes:
      - wiki_data:/data/wikis

volumes:
  wiki_data:
```

- [ ] Apply same change to `docker-compose.coolify.yml`.

- [ ] Add `WIKI_BASE_PATH` env var to mediator-ai service in both compose files:

```yaml
environment:
  - WIKI_BASE_PATH=/data/wikis
```

- [ ] Commit:

```bash
git add docker-compose.yml docker-compose.coolify.yml
git commit -m "feat: add shared wiki_data volume for Obsidian wiki files"
```

---

### Task 2: WikiWriter — create and update Obsidian `.md` nodes

**Files:**
- Create: `mediator-ai/src/wiki_writer.py`
- Test: `mediator-ai/tests/test_wiki_writer.py`

- [ ] Write failing tests in `test_wiki_writer.py`:

```python
import os
import tempfile
import pytest
from wiki_writer import WikiWriter, WikiNode

@pytest.fixture
def wiki(tmp_path):
    return WikiWriter(str(tmp_path))

def test_write_creates_file(wiki, tmp_path):
    node = WikiNode(
        owner_type="user",
        owner_id="user-123",
        folder="patterns",
        filename="avoidance.md",
        title="Avoidance Under Stress",
        node_type="pattern",
        tags=["avoidance", "stress"],
        confidence=0.8,
        body="Tends to withdraw from conflict when under pressure.",
        links=["need-for-space"],
    )
    wiki.write(node)
    path = tmp_path / "users" / "user-123" / "patterns" / "avoidance.md"
    assert path.exists()

def test_write_creates_valid_frontmatter(wiki, tmp_path):
    node = WikiNode(
        owner_type="user",
        owner_id="user-123",
        folder="needs",
        filename="need-recognition.md",
        title="Need for Recognition",
        node_type="need",
        tags=["recognition"],
        confidence=0.9,
        body="Needs acknowledgment of effort.",
        links=[],
    )
    wiki.write(node)
    content = (tmp_path / "users" / "user-123" / "needs" / "need-recognition.md").read_text()
    assert "type: need" in content
    assert "confidence: 0.9" in content
    assert "# Need for Recognition" in content

def test_write_updates_existing_file(wiki, tmp_path):
    node = WikiNode(
        owner_type="user", owner_id="u1", folder="patterns",
        filename="node.md", title="T", node_type="pattern",
        tags=[], confidence=0.5, body="original", links=[],
    )
    wiki.write(node)
    updated = WikiNode(
        owner_type="user", owner_id="u1", folder="patterns",
        filename="node.md", title="T", node_type="pattern",
        tags=[], confidence=0.8, body="updated body", links=[],
    )
    wiki.write(updated)
    content = (tmp_path / "users" / "u1" / "patterns" / "node.md").read_text()
    assert "updated body" in content
    assert "original" not in content

def test_read_all_nodes_returns_list(wiki, tmp_path):
    for i in range(3):
        wiki.write(WikiNode(
            owner_type="project", owner_id="p1", folder="themes",
            filename=f"theme-{i}.md", title=f"Theme {i}", node_type="theme",
            tags=[], confidence=0.7, body=f"body {i}", links=[],
        ))
    nodes = wiki.read_all("project", "p1")
    assert len(nodes) == 3
```

- [ ] Run tests to confirm they fail:

```bash
cd mediator-ai
python -m pytest tests/test_wiki_writer.py -v
```

Expected: ImportError

- [ ] Create `mediator-ai/src/wiki_writer.py`:

```python
import os
from dataclasses import dataclass, field
from datetime import datetime, timezone
from pathlib import Path

@dataclass
class WikiNode:
    owner_type: str        # "user" or "project"
    owner_id: str
    folder: str            # e.g. "patterns", "themes", "rounds"
    filename: str          # e.g. "avoidance-under-stress.md"
    title: str
    node_type: str         # "pattern", "need", "theme", "agreement", "round", "event"
    tags: list[str]
    confidence: float
    body: str              # self-contained prose, readable by LLM without following links
    links: list[str] = field(default_factory=list)


class WikiWriter:
    def __init__(self, base_path: str):
        self._base = Path(base_path)

    def _node_path(self, node: WikiNode) -> Path:
        root = "users" if node.owner_type == "user" else "projects"
        return self._base / root / node.owner_id / node.folder / node.filename

    def write(self, node: WikiNode) -> None:
        path = self._node_path(node)
        path.parent.mkdir(parents=True, exist_ok=True)
        existing = path.read_text(encoding="utf-8") if path.exists() else ""
        first_seen = self._extract_first_seen(existing) or datetime.now(timezone.utc).date().isoformat()
        tags_str = "\n  - ".join(node.tags)
        links_str = " ".join(f"[[{l}]]" for l in node.links)
        content = f"""---
type: {node.node_type}
tags:
  - {tags_str if tags_str else "untagged"}
confidence: {node.confidence}
first_seen: {first_seen}
last_updated: {datetime.now(timezone.utc).date().isoformat()}
---
# {node.title}
{node.body}
{links_str}
""".strip() + "\n"
        path.write_text(content, encoding="utf-8")

    def read_all(self, owner_type: str, owner_id: str) -> list[dict]:
        root = "users" if owner_type == "user" else "projects"
        base = self._base / root / owner_id
        if not base.exists():
            return []
        results = []
        for md_file in base.rglob("*.md"):
            if md_file.name == "index.md":
                continue
            results.append({
                "path": str(md_file.relative_to(self._base)),
                "content": md_file.read_text(encoding="utf-8"),
            })
        return results

    @staticmethod
    def _extract_first_seen(content: str) -> str | None:
        for line in content.splitlines():
            if line.startswith("first_seen:"):
                return line.split(":", 1)[1].strip()
        return None
```

- [ ] Run tests:

```bash
cd mediator-ai
python -m pytest tests/test_wiki_writer.py -v
```

Expected: 4 tests PASS

- [ ] Commit:

```bash
git add mediator-ai/src/wiki_writer.py mediator-ai/tests/test_wiki_writer.py
git commit -m "feat(ai): add WikiWriter — creates Obsidian .md nodes on shared volume"
```

---

### Task 3: ProfileSummarizer agent

**Files:**
- Create: `mediator-ai/src/agents/profile_summarizer.py`
- Test: `mediator-ai/tests/test_profile_summarizer.py`

- [ ] Write failing tests in `test_profile_summarizer.py`:

```python
import pytest
from unittest.mock import AsyncMock, patch
from agents.profile_summarizer import extract_profile_nodes

MOCK_LLM_RESPONSE = """\
NODES
pattern|avoidance-stress.md|Avoidance Under Stress|avoidance,stress|0.8|Tends to withdraw when overwhelmed.
need|need-recognition.md|Need for Recognition|recognition|0.9|Needs acknowledgment of effort and presence.
END_NODES
"""

@pytest.mark.asyncio
async def test_extract_profile_nodes_returns_list():
    with patch("agents.profile_summarizer.get_client") as mock_client:
        mock_response = AsyncMock()
        mock_response.choices = [AsyncMock()]
        mock_response.choices[0].message.content = MOCK_LLM_RESPONSE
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

@pytest.mark.asyncio
async def test_extract_profile_nodes_handles_empty_response():
    with patch("agents.profile_summarizer.get_client") as mock_client:
        mock_response = AsyncMock()
        mock_response.choices = [AsyncMock()]
        mock_response.choices[0].message.content = "NODES\nEND_NODES"
        mock_client.return_value.chat.completions.create = AsyncMock(return_value=mock_response)
        nodes = await extract_profile_nodes("Alex", "", 1)
    assert nodes == []
```

- [ ] Create `mediator-ai/src/agents/profile_summarizer.py`:

```python
import re
from llm import get_client, MODEL
from wiki_writer import WikiNode
from log import get_logger

log = get_logger("profile_summarizer")

SYSTEM = """You extract personal psychological patterns and needs from a coaching session summary.
Output ONLY the structured block below — no prose, no explanation.

Format:
NODES
{node_type}|{filename}|{title}|{comma_tags}|{confidence_0_to_1}|{self_contained_body_one_line}
END_NODES

node_type: pattern | need | value | event
filename: lowercase-kebab-case.md
confidence: 0.0–1.0 (how strongly evidenced from this session alone)
body: one sentence, self-contained — readable by an LLM without context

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
    return _parse_nodes(text, display_name)


def _parse_nodes(text: str, owner_hint: str) -> list[WikiNode]:
    block = re.search(r"NODES\n(.*?)\nEND_NODES", text, re.DOTALL)
    if not block:
        return []
    nodes = []
    for line in block.group(1).strip().splitlines():
        parts = line.split("|")
        if len(parts) != 6:
            continue
        node_type, filename, title, tags_str, conf_str, body = parts
        try:
            confidence = float(conf_str.strip())
        except ValueError:
            confidence = 0.5
        folder = _folder_for_type(node_type.strip())
        nodes.append(WikiNode(
            owner_type="user",
            owner_id="",          # filled in by caller
            folder=folder,
            filename=filename.strip(),
            title=title.strip(),
            node_type=node_type.strip(),
            tags=[t.strip() for t in tags_str.split(",") if t.strip()],
            confidence=confidence,
            body=body.strip(),
        ))
    return nodes


def _folder_for_type(node_type: str) -> str:
    return {"pattern": "patterns", "need": "needs", "value": "values", "event": "events"}.get(
        node_type, "misc"
    )
```

- [ ] Run tests:

```bash
cd mediator-ai
python -m pytest tests/test_profile_summarizer.py -v
```

Expected: 2 tests PASS

- [ ] Commit:

```bash
git add mediator-ai/src/agents/profile_summarizer.py mediator-ai/tests/test_profile_summarizer.py
git commit -m "feat(ai): add ProfileSummarizer — extracts wiki nodes from coaching session"
```

---

### Task 4: ProjectSummarizer agent

**Files:**
- Create: `mediator-ai/src/agents/project_summarizer.py`
- Test: `mediator-ai/tests/test_project_summarizer.py`

- [ ] Write failing tests in `test_project_summarizer.py`:

```python
import pytest
from unittest.mock import AsyncMock, patch
from agents.project_summarizer import extract_project_nodes

MOCK_RESPONSE = """\
NODES
theme|communication-fatigue.md|Communication Fatigue|communication,fatigue|0.9|Both partners feel exhausted by repeated misunderstandings.
agreement|tuesday-checkins.md|Tuesday Check-ins Agreement|agreement,routine|1.0|Agreed to have a dedicated check-in every Tuesday evening.
END_NODES
"""

@pytest.mark.asyncio
async def test_extract_project_nodes_returns_nodes():
    with patch("agents.project_summarizer.get_client") as mock_client:
        mock_response = AsyncMock()
        mock_response.choices = [AsyncMock()]
        mock_response.choices[0].message.content = MOCK_RESPONSE
        mock_client.return_value.chat.completions.create = AsyncMock(return_value=mock_response)
        nodes = await extract_project_nodes(
            shared_report="Both feel communication is exhausting. Agreed on Tuesday check-ins.",
            name_a="Alex",
            name_b="Sam",
            round_number=1,
        )
    assert len(nodes) == 2
    assert nodes[1].node_type == "agreement"
    assert nodes[1].folder == "agreements"
```

- [ ] Create `mediator-ai/src/agents/project_summarizer.py`:

```python
import re
from llm import get_client, MODEL
from wiki_writer import WikiNode
from log import get_logger

log = get_logger("project_summarizer")

SYSTEM = """You extract shared relationship patterns, themes, and agreements from a couples mediation session report.
Output ONLY the structured block below — no prose.

Format:
NODES
{node_type}|{filename}|{title}|{comma_tags}|{confidence_0_to_1}|{self_contained_body_one_line}
END_NODES

node_type: theme | agreement | unresolved | milestone
filename: lowercase-kebab-case.md
body: one sentence that an LLM can read in isolation without needing other context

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
        if len(parts) != 6:
            continue
        node_type, filename, title, tags_str, conf_str, body = parts
        try:
            confidence = float(conf_str.strip())
        except ValueError:
            confidence = 0.5
        folder = _folder_for_type(node_type.strip())
        nodes.append(WikiNode(
            owner_type="project",
            owner_id="",          # filled in by caller
            folder=folder,
            filename=filename.strip(),
            title=title.strip(),
            node_type=node_type.strip(),
            tags=[t.strip() for t in tags_str.split(",") if t.strip()],
            confidence=confidence,
            body=body.strip(),
        ))
    return nodes


def _folder_for_type(node_type: str) -> str:
    return {
        "theme": "themes",
        "agreement": "agreements",
        "unresolved": "unresolved",
        "milestone": "evolution",
    }.get(node_type, "misc")
```

- [ ] Run tests:

```bash
cd mediator-ai
python -m pytest tests/test_project_summarizer.py -v
```

Expected: 1 test PASS

- [ ] Commit:

```bash
git add mediator-ai/src/agents/project_summarizer.py mediator-ai/tests/test_project_summarizer.py
git commit -m "feat(ai): add ProjectSummarizer — extracts shared themes and agreements"
```

---

### Task 5: WikiMaintenanceAgent — dedup and cleanup

**Files:**
- Create: `mediator-ai/src/wiki_maintenance.py`
- Test: `mediator-ai/tests/test_wiki_maintenance.py`

- [ ] Write failing tests in `test_wiki_maintenance.py`:

```python
import pytest
from pathlib import Path
from wiki_writer import WikiWriter, WikiNode
from wiki_maintenance import archive_low_confidence, find_duplicate_filenames

@pytest.fixture
def wiki(tmp_path):
    return WikiWriter(str(tmp_path))

def _write_node(wiki, owner_id, folder, filename, confidence):
    wiki.write(WikiNode(
        owner_type="user", owner_id=owner_id, folder=folder,
        filename=filename, title=filename, node_type="pattern",
        tags=[], confidence=confidence, body="body", links=[],
    ))

def test_archive_low_confidence_moves_file(wiki, tmp_path):
    _write_node(wiki, "u1", "patterns", "weak.md", confidence=0.2)
    archive_low_confidence(wiki, "user", "u1", threshold=0.3)
    assert not (tmp_path / "users" / "u1" / "patterns" / "weak.md").exists()
    assert (tmp_path / "users" / "u1" / "archived" / "weak.md").exists()

def test_archive_low_confidence_keeps_high(wiki, tmp_path):
    _write_node(wiki, "u1", "patterns", "strong.md", confidence=0.8)
    archive_low_confidence(wiki, "user", "u1", threshold=0.3)
    assert (tmp_path / "users" / "u1" / "patterns" / "strong.md").exists()

def test_find_duplicate_filenames_detects_same_name(wiki, tmp_path):
    _write_node(wiki, "u1", "patterns", "tension.md", confidence=0.7)
    _write_node(wiki, "u1", "needs", "tension.md", confidence=0.6)
    dupes = find_duplicate_filenames(wiki, "user", "u1")
    assert "tension.md" in dupes
```

- [ ] Create `mediator-ai/src/wiki_maintenance.py`:

```python
import re
import shutil
from pathlib import Path
from wiki_writer import WikiWriter
from log import get_logger

log = get_logger("wiki_maintenance")


def archive_low_confidence(writer: WikiWriter, owner_type: str, owner_id: str,
                            threshold: float = 0.3) -> list[str]:
    root = "users" if owner_type == "user" else "projects"
    base = writer._base / root / owner_id
    archived = []
    if not base.exists():
        return archived
    for md_file in list(base.rglob("*.md")):
        if "archived" in md_file.parts:
            continue
        if md_file.name == "index.md":
            continue
        conf = _read_confidence(md_file)
        if conf is not None and conf < threshold:
            dest = base / "archived" / md_file.name
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.move(str(md_file), str(dest))
            log.info("archived low-confidence node %s (conf=%.2f)", md_file.name, conf)
            archived.append(md_file.name)
    return archived


def find_duplicate_filenames(writer: WikiWriter, owner_type: str, owner_id: str) -> list[str]:
    root = "users" if owner_type == "user" else "projects"
    base = writer._base / root / owner_id
    if not base.exists():
        return []
    seen: dict[str, list[Path]] = {}
    for md_file in base.rglob("*.md"):
        if "archived" in md_file.parts or md_file.name == "index.md":
            continue
        seen.setdefault(md_file.name, []).append(md_file)
    return [name for name, paths in seen.items() if len(paths) > 1]


def _read_confidence(path: Path) -> float | None:
    for line in path.read_text(encoding="utf-8").splitlines():
        if line.startswith("confidence:"):
            try:
                return float(line.split(":", 1)[1].strip())
            except ValueError:
                return None
    return None
```

- [ ] Run tests:

```bash
cd mediator-ai
python -m pytest tests/test_wiki_maintenance.py -v
```

Expected: 3 tests PASS

- [ ] Commit:

```bash
git add mediator-ai/src/wiki_maintenance.py mediator-ai/tests/test_wiki_maintenance.py
git commit -m "feat(ai): add WikiMaintenance — archive low-confidence nodes, detect dupes"
```

---

### Task 6: `/wiki/update-session` endpoint

**Files:**
- Modify: `mediator-ai/src/api.py`
- Test: `mediator-ai/tests/test_wiki_update.py`

- [ ] Write failing test in `test_wiki_update.py`:

```python
import os
import pytest
from fastapi.testclient import TestClient
from unittest.mock import AsyncMock, patch

os.environ.setdefault("WIKI_BASE_PATH", "/tmp/test-wiki")

from api import app

client = TestClient(app)

def test_wiki_update_session_returns_200():
    with patch("api.extract_profile_nodes", new_callable=AsyncMock, return_value=[]), \
         patch("api.extract_project_nodes", new_callable=AsyncMock, return_value=[]):
        response = client.post("/wiki/update-session", json={
            "relationship_id": "rel-001",
            "round_number": 1,
            "participants": [
                {"user_id": "user-a", "display_name": "Alex", "personal_summary": "I feel unheard."},
                {"user_id": "user-b", "display_name": "Sam", "personal_summary": "I feel dismissed."},
            ],
            "shared_report": "Both feel communication is exhausting.",
            "name_a": "Alex",
            "name_b": "Sam",
        })
    assert response.status_code == 200
    assert "nodes_written" in response.json()
```

- [ ] Add the endpoint to `api.py`:

```python
import os
from wiki_writer import WikiWriter, WikiNode
from wiki_maintenance import archive_low_confidence
from agents.profile_summarizer import extract_profile_nodes
from agents.project_summarizer import extract_project_nodes

WIKI_BASE_PATH = os.environ.get("WIKI_BASE_PATH", "/data/wikis")


class WikiParticipant(BaseModel):
    user_id: str
    display_name: str
    personal_summary: str


class WikiUpdateRequest(BaseModel):
    relationship_id: str
    round_number: int
    participants: list[WikiParticipant]
    shared_report: str
    name_a: str = ""
    name_b: str = ""


@app.post("/wiki/update-session")
async def wiki_update_session(req: WikiUpdateRequest):
    writer = WikiWriter(WIKI_BASE_PATH)
    total_written = 0

    # Update each participant's profile wiki
    for participant in req.participants:
        nodes = await extract_profile_nodes(
            display_name=participant.display_name,
            personal_summary=participant.personal_summary,
            round_number=req.round_number,
        )
        for node in nodes:
            node.owner_id = participant.user_id
            writer.write(node)
        archive_low_confidence(writer, "user", participant.user_id)
        total_written += len(nodes)

    # Write round summary node to project wiki
    round_node = WikiNode(
        owner_type="project",
        owner_id=req.relationship_id,
        folder="rounds",
        filename=f"round-{req.round_number:02d}.md",
        title=f"Round {req.round_number}",
        node_type="round",
        tags=["round", f"round-{req.round_number}"],
        confidence=1.0,
        body=req.shared_report[:500],
    )
    writer.write(round_node)
    total_written += 1

    # Extract and write project-level theme/agreement nodes
    project_nodes = await extract_project_nodes(
        shared_report=req.shared_report,
        name_a=req.name_a,
        name_b=req.name_b,
        round_number=req.round_number,
    )
    for node in project_nodes:
        node.owner_id = req.relationship_id
        writer.write(node)
    archive_low_confidence(writer, "project", req.relationship_id)
    total_written += len(project_nodes)

    log.info("wiki_update_session: rel=%s round=%d nodes_written=%d",
             req.relationship_id, req.round_number, total_written)
    return {"nodes_written": total_written}
```

- [ ] Run test:

```bash
cd mediator-ai
python -m pytest tests/test_wiki_update.py -v
```

Expected: 1 test PASS

- [ ] Commit:

```bash
git add mediator-ai/src/api.py mediator-ai/tests/test_wiki_update.py
git commit -m "feat(ai): add /wiki/update-session endpoint — writes profile and project wiki nodes"
```

---

### Task 7: Inject wiki context into CoachAgent

**Files:**
- Modify: `mediator-ai/src/agents/coach.py`
- Modify: `mediator-ai/src/api.py`

- [ ] Modify `get_coach_response` in `coach.py` to accept optional context:

```python
async def get_coach_response(
    display_name: str,
    dialog: list[dict],
    wiki_context: str = "",
    history_context: str = "",
) -> dict:
    client = get_client()
    messages = dialog if dialog else [{"role": "user", "content": "Я готов(а) начать"}]

    def _keep_reasoning(msg: dict) -> dict:
        if msg.get("role") == "assistant" and "reasoning_content" in msg:
            return {**msg}
        return {k: v for k, v in msg.items() if k in ("role", "content")}

    system_content = SYSTEM.replace("{name}", display_name)
    if history_context:
        system_content += f"\n\n---\nПредыдущие раунды:\n{history_context}"
    if wiki_context:
        system_content += f"\n\n---\nЛичный профиль {display_name}:\n{wiki_context}"

    system_msg = {"role": "system", "content": system_content}
    clean_messages = [_keep_reasoning(m) for m in messages]

    response = await client.chat.completions.create(
        model=MODEL,
        max_tokens=4000,
        temperature=TEMPERATURE,
        messages=[system_msg] + clean_messages
    )
    if not response.choices:
        log.warning("coach: no choices in response")
        return {"message": "", "is_complete": False, "reasoning_content": None}
    text = response.choices[0].message.content or ""
    reasoning = getattr(response.choices[0].message, "reasoning_content", None)
    if not text:
        log.warning("coach: empty content (reasoning_content present=%s)", bool(reasoning))
    if "COACHING_COMPLETE" in text:
        log.info("coach: COACHING_COMPLETE detected")
        match = re.search(r'\{.*\}', text, re.DOTALL)
        raw = match.group(0) if match else None
        try:
            nvc_data = json.loads(raw) if raw else {}
        except json.JSONDecodeError:
            nvc_data = {}
        return {
            "message": text.split("COACHING_COMPLETE")[0].strip(),
            "is_complete": True,
            "nvc_json": json.dumps(nvc_data),
            "reasoning_content": reasoning,
        }
    return {"message": text, "is_complete": False, "reasoning_content": reasoning}
```

- [ ] Update `CoachRequest` model in `api.py` to accept optional context fields:

```python
class CoachRequest(BaseModel):
    display_name: str
    dialog: list[dict]
    wiki_context: str = ""
    history_context: str = ""
```

- [ ] Update the `/coach/message` handler to pass context through:

```python
@app.post("/coach/message")
async def coach_message(req: CoachRequest):
    log.info("coach/message: name=%s, dialog=%d msgs, has_wiki=%s, has_history=%s",
             req.display_name, len(req.dialog), bool(req.wiki_context), bool(req.history_context))
    result = await get_coach_response(
        req.display_name, req.dialog, req.wiki_context, req.history_context)
    log.info("coach/message done: is_complete=%s", result.get("is_complete"))
    return result
```

- [ ] Run existing coach tests to confirm nothing broke:

```bash
cd mediator-ai
python -m pytest tests/test_coach.py tests/test_coach_prompt.py -v
```

Expected: all PASS

- [ ] Commit:

```bash
git add mediator-ai/src/agents/coach.py mediator-ai/src/api.py
git commit -m "feat(ai): inject wiki_context and history_context into CoachAgent system prompt"
```

---

### Task 8: mediator-api calls wiki update after ReportsReady

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Services/IAiGatewayService.cs`
- Modify: `mediator-api/src/Mediator.Api/Services/AiGatewayService.cs`
- Modify: `mediator-api/src/Mediator.Api/Services/SessionService.cs`

- [ ] Add `UpdateSessionWikiAsync` to `IAiGatewayService.cs`:

```csharp
Task UpdateSessionWikiAsync(Guid relationshipId, int roundNumber,
    IEnumerable<(Guid UserId, string DisplayName, string PersonalSummary)> participants,
    string sharedReport, string nameA, string nameB);
```

- [ ] Implement in `AiGatewayService.cs` (add method):

```csharp
public async Task UpdateSessionWikiAsync(Guid relationshipId, int roundNumber,
    IEnumerable<(Guid UserId, string DisplayName, string PersonalSummary)> participants,
    string sharedReport, string nameA, string nameB)
{
    var payload = new
    {
        relationship_id = relationshipId.ToString(),
        round_number = roundNumber,
        participants = participants.Select(p => new
        {
            user_id = p.UserId.ToString(),
            display_name = p.DisplayName,
            personal_summary = p.PersonalSummary,
        }),
        shared_report = sharedReport,
        name_a = nameA,
        name_b = nameB,
    };
    var response = await _http.PostAsJsonAsync("wiki/update-session", payload);
    response.EnsureSuccessStatusCode();
}
```

- [ ] Call `UpdateSessionWikiAsync` in `SessionService.SaveReportsAsync` after saving reports — only when the session has a `RelationshipId` and participants have `UserId`:

```csharp
// At the end of SaveReportsAsync, after session.Status = SessionStatus.ReportsReady:
if (session.RelationshipId.HasValue &&
    partA.UserId.HasValue && partB.UserId.HasValue)
{
    // Fire-and-forget: wiki update is best-effort, not blocking
    _ = _aiGateway.UpdateSessionWikiAsync(
        session.RelationshipId.Value,
        session.RoundNumber,
        new[]
        {
            (partA.UserId.Value, partA.DisplayName, ""),   // personal summary passed as empty
            (partB.UserId.Value, partB.DisplayName, ""),   // mediator-ai reads from SharedOutput
        },
        encShared,
        partA.DisplayName,
        partB.DisplayName
    );
}
```

Note: The shared report (`encShared`) passed here is the encrypted blob. For the wiki, mediator-ai needs the *decrypted* shared report. Inject `IEncryptionService` into `SessionService` to decrypt before calling wiki update. Update `SessionService` constructor to accept `IEncryptionService`:

```csharp
private readonly AppDbContext _db;
private readonly IAiGatewayService _aiGateway;
private readonly IEncryptionService _encryption;

public SessionService(AppDbContext db, IAiGatewayService aiGateway, IEncryptionService encryption)
{
    _db = db; _aiGateway = aiGateway; _encryption = encryption;
}
```

Then decrypt before the wiki call:

```csharp
var decryptedShared = _encryption.Decrypt(encShared);
_ = _aiGateway.UpdateSessionWikiAsync(
    session.RelationshipId.Value, session.RoundNumber,
    new[] {
        (partA.UserId.Value, partA.DisplayName, ""),
        (partB.UserId.Value, partB.DisplayName, ""),
    },
    decryptedShared, partA.DisplayName, partB.DisplayName);
```

- [ ] Update DI registration in `Program.cs` — `SessionService` now needs `IAiGatewayService` and `IEncryptionService` (both already registered; just update the `AddScoped` if needed since they're auto-resolved).

- [ ] Build:

```bash
cd mediator-api
dotnet build src/Mediator.Api/
```

Expected: Build succeeded

- [ ] Run all tests:

```bash
cd mediator-api && dotnet test tests/
cd ../mediator-ai && python -m pytest tests/ -v
```

Expected: all PASS

- [ ] Commit:

```bash
git add mediator-api/src/ mediator-ai/src/
git commit -m "feat: trigger wiki update from mediator-api after session ReportsReady"
```

---

### Task 9: Wiki download endpoint + read wiki context in CoachRequest

**Files:**
- Create: `mediator-api/src/Mediator.Api/Controllers/WikiController.cs`
- Modify: `mediator-api/src/Mediator.Api/Services/AiGatewayService.cs`

- [ ] Create `WikiController.cs` for zip download:

```csharp
using System.IO.Compression;
using System.Security.Claims;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/wiki"), Authorize]
public class WikiController : ControllerBase
{
    private readonly IRelationshipService _relationships;
    private readonly string _wikiBasePath;

    public WikiController(IRelationshipService relationships, IConfiguration config)
    {
        _relationships = relationships;
        _wikiBasePath = config["WikiBasePath"] ?? "/data/wikis";
    }

    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue("sub")!);

    [HttpGet("profile/download")]
    public IActionResult DownloadProfileWiki()
    {
        var userDir = Path.Combine(_wikiBasePath, "users", UserId.ToString());
        if (!Directory.Exists(userDir))
            return NotFound(new { error = "No wiki found for this user." });
        return ZipDirectory(userDir, $"profile-wiki-{UserId}.zip");
    }

    [HttpGet("project/download")]
    public async Task<IActionResult> DownloadProjectWiki()
    {
        var rel = await _relationships.GetActiveAsync(UserId);
        if (rel is null) return NotFound(new { error = "No active relationship." });
        var projectDir = Path.Combine(_wikiBasePath, "projects", rel.Id.ToString());
        if (!Directory.Exists(projectDir))
            return NotFound(new { error = "No project wiki yet — complete a session first." });
        return ZipDirectory(projectDir, $"project-wiki-{rel.Id}.zip");
    }

    private FileResult ZipDirectory(string sourceDir, string zipName)
    {
        var ms = new MemoryStream();
        ZipFile.CreateFromDirectory(sourceDir, ms, CompressionLevel.Fastest, includeBaseDirectory: false);
        ms.Position = 0;
        return File(ms, "application/zip", zipName);
    }
}
```

- [ ] Add `WikiBasePath` to `appsettings.json`:

```json
"WikiBasePath": "/data/wikis"
```

- [ ] Build:

```bash
cd mediator-api
dotnet build src/Mediator.Api/
```

Expected: Build succeeded

- [ ] Commit:

```bash
git add mediator-api/src/Mediator.Api/Controllers/WikiController.cs
git commit -m "feat(api): add wiki download endpoints — profile and project vault as zip"
```

---

### Task 10: `/wiki/context` endpoint — read wiki for AI injection

**Files:**
- Modify: `mediator-ai/src/api.py`

This endpoint is called by mediator-api's `CoachingController` before each `/coach/message` call. It reads the user's profile wiki and the project history wiki from the volume, formats them as plain text, and returns them ready for injection into the coach system prompt.

- [ ] Add the endpoint to `api.py`:

```python
class WikiContextRequest(BaseModel):
    user_id: str
    relationship_id: str = ""


@app.post("/wiki/context")
async def wiki_context(req: WikiContextRequest):
    writer = WikiWriter(WIKI_BASE_PATH)

    # User profile context — all nodes, formatted as compact text
    profile_nodes = writer.read_all("user", req.user_id)
    wiki_context_str = _format_nodes_for_llm(profile_nodes)

    # Project history context — rounds/ only for now
    history_parts = []
    if req.relationship_id:
        all_project_nodes = writer.read_all("project", req.relationship_id)
        round_nodes = [n for n in all_project_nodes if "/rounds/" in n["path"]]
        history_parts = [_strip_frontmatter(n["content"]) for n in round_nodes]
    history_context_str = "\n\n".join(history_parts)

    return {
        "wiki_context": wiki_context_str,
        "history_context": history_context_str,
    }


def _format_nodes_for_llm(nodes: list[dict]) -> str:
    parts = []
    for node in nodes:
        parts.append(_strip_frontmatter(node["content"]))
    return "\n\n".join(parts)


def _strip_frontmatter(content: str) -> str:
    """Remove YAML frontmatter, keep title and body for LLM readability."""
    lines = content.splitlines()
    if not lines or lines[0].strip() != "---":
        return content
    try:
        end = lines.index("---", 1)
        return "\n".join(lines[end + 1:]).strip()
    except ValueError:
        return content
```

- [ ] Also add `GetWikiContextAsync` to `IAiGatewayService.cs` and `AiGatewayService.cs` in mediator-api:

In `IAiGatewayService.cs`:
```csharp
Task<(string WikiContext, string HistoryContext)> GetWikiContextAsync(
    Guid userId, Guid? relationshipId);
```

In `AiGatewayService.cs`:
```csharp
public async Task<(string WikiContext, string HistoryContext)> GetWikiContextAsync(
    Guid userId, Guid? relationshipId)
{
    var payload = new
    {
        user_id = userId.ToString(),
        relationship_id = relationshipId?.ToString() ?? "",
    };
    var response = await _http.PostAsJsonAsync("wiki/context", payload);
    if (!response.IsSuccessStatusCode) return (string.Empty, string.Empty);
    var data = await response.Content.ReadFromJsonAsync<WikiContextResponse>();
    return (data?.WikiContext ?? string.Empty, data?.HistoryContext ?? string.Empty);
}

private record WikiContextResponse(string WikiContext, string HistoryContext);
```

- [ ] Update `GetCoachResponseAsync` signature in `IAiGatewayService.cs` and `AiGatewayService.cs` to accept context:

In `IAiGatewayService.cs`:
```csharp
Task<CoachResponse> GetCoachResponseAsync(string displayName, List<object> dialog,
    string wikiContext = "", string historyContext = "");
```

In `AiGatewayService.cs` — update the `GetCoachResponseAsync` method to pass context fields:
```csharp
public async Task<CoachResponse> GetCoachResponseAsync(string displayName, List<object> dialog,
    string wikiContext = "", string historyContext = "")
{
    var payload = new { display_name = displayName, dialog, wiki_context = wikiContext, history_context = historyContext };
    var response = await _http.PostAsJsonAsync("coach/message", payload);
    response.EnsureSuccessStatusCode();
    var data = await response.Content.ReadFromJsonAsync<CoachResponseData>()
        ?? throw new InvalidOperationException("Empty coach response");
    return new CoachResponse(data.Message, data.IsComplete, data.NvcJson, data.ReasoningContent);
}
```

- [ ] Update `CoachingController.SendMessage` to fetch wiki context and pass it through:

```csharp
[HttpPost("{token}/message")]
public async Task<IActionResult> SendMessage(Guid token, [FromBody] CoachMessageRequest req)
{
    var p = await _sessions.GetParticipantByTokenAsync(token);
    if (p is null) { _log.LogWarning("coach/message: unknown token {Token}", token); return NotFound(); }

    string wikiContext = string.Empty, historyContext = string.Empty;
    if (p.UserId.HasValue)
    {
        Guid? relId = p.Session.RelationshipId;
        (wikiContext, historyContext) = await _ai.GetWikiContextAsync(p.UserId.Value, relId);
    }

    _log.LogInformation("coach/message: session {SessionId} name={Name} dialog={Count} msgs has_wiki={Wiki}",
        p.SessionId, p.DisplayName, req.Dialog.Count, !string.IsNullOrEmpty(wikiContext));
    var response = await _ai.GetCoachResponseAsync(p.DisplayName, req.Dialog, wikiContext, historyContext);
    await _sessions.SaveCoachingDialogAsync(token,
        _enc.Encrypt(JsonSerializer.Serialize(req.Dialog)), response.IsComplete);
    return Ok(new { message = response.Message, isComplete = response.IsComplete });
}
```

Note: `p.Session.RelationshipId` requires the `Session` to be loaded with its `RelationshipId`. Verify that `GetParticipantByTokenAsync` includes `Session` with full data (it already does via `.Include(p => p.Session).ThenInclude(s => s.Participants)`).

- [ ] Run tests:

```bash
cd mediator-ai && python -m pytest tests/ -v
cd ../mediator-api && dotnet test tests/
```

Expected: all PASS

- [ ] Commit:

```bash
git add mediator-ai/src/api.py
git add mediator-api/src/Mediator.Api/Services/
git add mediator-api/src/Mediator.Api/Controllers/CoachingController.cs
git commit -m "feat: wire wiki context into CoachAgent — profile and history injected per session"
```

---

**Plan B complete.** Plan C (frontend) can now be started.
