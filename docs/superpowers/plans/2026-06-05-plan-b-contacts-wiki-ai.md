# Plan B: Contacts/Sessions/Rounds — mediator-ai Wiki Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Move the project wiki from relationship-keyed flat rounds (`раунды/раунд-NN`) to contact-keyed session-grouped rounds (`сессии/{slug}/{slug}-раунд-NN`), and scope coaching history context to the current session plus pair-level themes.

**Architecture:** Contract change in `/wiki/update-session` and `/wiki/context` (new fields `contact_id`, `session_slug`, `session_topic`); round node names embed the session slug because Obsidian node names must be unique vault-wide. Pair-level folders (темы/соглашения/нерешённое/эволюция) unchanged. Spec: `docs/superpowers/specs/2026-06-05-contacts-sessions-rounds-design.md`.

**Tech Stack:** Python 3.12, FastAPI, pytest.

**Build/test commands** (run from `mediator-ai/`):
- All tests: `python -m pytest tests/ -q`
- One file: `python -m pytest tests/test_wiki_update.py -v`

**CROSS-SERVICE CONTRACT (change together, same deploy):**
1. Round folder prefix `сессии/` — `api.py` writes it, `WikiVaultBuilder.cs` (Plan A8) collects `_index` round links from it.
2. Request fields `contact_id`/`session_slug`/`session_topic` — `AiGatewayService.cs` (Plan A7) sends them.
3. `Slug.Make` (C#, Plan A5) must normalize identically to `safe_filename` stem (Python) — the slug is computed in C# and used as a folder name here.

---

### Task B1: WikiUpdateRequest contract + session-slugged round nodes (api.py)

**Files:**
- Modify: `src/api.py` (WikiUpdateRequest, `/wiki/update-session`)
- Test: `tests/test_wiki_update.py`

- [ ] **Step 1: Update the request fixtures in `tests/test_wiki_update.py`.** Replace every payload's `"relationship_id": <id>` with:

```python
"contact_id": "rel-1",          # keep the same id VALUE so path assertions only change shape
"session_slug": "уборка",
"session_topic": "Уборка",
```

and update assertions:
- round file path: `projects/rel-1/раунды/раунд-01.md` → `projects/rel-1/сессии/уборка/уборка-раунд-01.md`
- round node title: `Раунд 1` → `Тема «Уборка» — раунд 1`
- round tags: `["раунд", "раунд-1"]` → `["раунд", "уборка"]`
- persona/user link assertions referencing `раунд-01` → `уборка-раунд-01`

- [ ] **Step 2: Run:** `python -m pytest tests/test_wiki_update.py -v` → FAIL (unknown field / wrong paths).

- [ ] **Step 3: Update `api.py`.** `WikiUpdateRequest` becomes:

```python
class WikiUpdateRequest(BaseModel):
    contact_id: str
    session_slug: str
    session_topic: str = ""
    round_number: int
    participants: list[WikiParticipant]
    shared_report: str
    name_a: str = ""
    name_b: str = ""
```

In `wiki_update_session`:

```python
round_filename = f"{req.session_slug}-раунд-{req.round_number:02d}"
session_folder = f"сессии/{req.session_slug}"
```

- every `req.relationship_id` → `req.contact_id` (owner_id for project nodes, log lines)
- round hub node:

```python
round_node = WikiNode(
    owner_type="project",
    owner_id=req.contact_id,
    folder=session_folder,
    filename=f"{round_filename}.md",
    title=f"Тема «{req.session_topic}» — раунд {req.round_number}",
    node_type="round",
    tags=["раунд", req.session_slug],
    confidence=1.0,
    body=req.shared_report[:500],
)
```

- round-stem collection (feeds cross-level links from persona side):

```python
project_round_stems = sorted(
    e["filename_no_ext"] for e in writer.list_catalog("project", req.contact_id)
    if e["folder"].startswith("сессии")
)
```

(`list_catalog` returns `folder` as the relative parent dir — `сессии/уборка` — so `startswith` is the right test.)

- the project linker call passes the full round filename now (B2 changes its signature):

```python
round_body, project_links = await link_project_wiki(
    format_catalog(project_catalog), req.round_number, round_filename)
project_links = validate_links(project_links, project_valid)
if round_body:
    round_node.body = round_body
    round_node.links = project_links.pop(round_filename, [])
    writer.write(round_node)
```

- [ ] **Step 4: Run:** `python -m pytest tests/test_wiki_update.py -v` → PASS (linker test fixes come in B2 if its mocks pin the old signature — fix those too).

- [ ] **Step 5: Commit:**

```bash
git add src/api.py tests/test_wiki_update.py
git commit -m "feat(ai): wiki update keyed by contact, rounds grouped by session slug"
```

---

### Task B2: wiki_linker — slugged round names

**Files:**
- Modify: `src/agents/wiki_linker.py`
- Test: `tests/test_wiki_linker.py`

- [ ] **Step 1: Update tests** in `test_wiki_linker.py`: `link_project_wiki` now takes `round_filename: str` instead of deriving `раунд-{n:02d}` itself; mocked-LLM tests asserting prompt content change `раунд-01` → `уборка-раунд-01`. `link_user_wiki` is unchanged in signature (it already takes `project_round_stems` — values just become slugged).

- [ ] **Step 2: Run** → FAIL.

- [ ] **Step 3: Implement.** In `wiki_linker.py`:

```python
async def link_project_wiki(
    catalog: str, round_number: int, round_filename: str
) -> tuple[str, dict[str, list[str]]]:
```

Inside, every prompt fragment that previously said `раунд-{round_number:02d}` now interpolates `{round_filename}` (e.g. `f"(round note filename: {round_filename})"`). The round body/links parsing is untouched. In the user-side prompt the wording "round notes (раунд-NN)" becomes "round notes (имена вида тема-раунд-NN)".

- [ ] **Step 4: Run:** `python -m pytest tests/test_wiki_linker.py tests/test_wiki_update.py -v` → PASS.

- [ ] **Step 5: Commit:**

```bash
git add src/agents/wiki_linker.py tests/test_wiki_linker.py
git commit -m "feat(ai): linker takes explicit session-slugged round filename"
```

---

### Task B3: /wiki/context — session scoping + pair themes

**Files:**
- Modify: `src/api.py` (WikiContextRequest, `wiki_context`)
- Test: `tests/test_api.py` (or wherever `/wiki/context` is covered — check `grep -l "wiki/context" tests/`)

- [ ] **Step 1: Write/extend failing test** (in the file that currently covers `/wiki/context`; create `tests/test_wiki_context.py` if none):

```python
import pytest
from fastapi.testclient import TestClient


@pytest.fixture
def wiki_env(tmp_path, monkeypatch):
    monkeypatch.setattr("api.WIKI_BASE_PATH", str(tmp_path))
    # persona node
    user_dir = tmp_path / "users" / "u1"
    user_dir.mkdir(parents=True)
    (user_dir / "персона.md").write_text(
        "---\ntype: persona\n---\n# Ольга\nПортрет\n", encoding="utf-8")
    # contact wiki: two sessions + pair-level theme
    proj = tmp_path / "projects" / "c1"
    (proj / "сессии" / "уборка").mkdir(parents=True)
    (proj / "сессии" / "отпуск").mkdir(parents=True)
    (proj / "темы").mkdir(parents=True)
    (proj / "сессии" / "уборка" / "уборка-раунд-01.md").write_text(
        "---\ntype: round\n---\n# Тема «Уборка» — раунд 1\nИтог уборки\n", encoding="utf-8")
    (proj / "сессии" / "отпуск" / "отпуск-раунд-01.md").write_text(
        "---\ntype: round\n---\n# Тема «Отпуск» — раунд 1\nИтог отпуска\n", encoding="utf-8")
    (proj / "темы" / "взаимные-упрёки.md").write_text(
        "---\ntype: theme\n---\n# Взаимные упрёки\nПаттерн пары\n", encoding="utf-8")
    return tmp_path


def test_context_scopes_history_to_current_session_plus_pair_themes(wiki_env):
    from api import app
    client = TestClient(app)
    res = client.post("/wiki/context", json={
        "user_id": "u1", "contact_id": "c1", "session_slug": "уборка"})
    assert res.status_code == 200
    data = res.json()
    assert "Портрет" in data["wiki_context"]
    assert "Итог уборки" in data["history_context"]        # current session round
    assert "Взаимные упрёки" in data["history_context"]    # pair-level theme
    assert "Итог отпуска" not in data["history_context"]   # OTHER session excluded


def test_context_without_session_slug_returns_pair_themes_only(wiki_env):
    from api import app
    client = TestClient(app)
    res = client.post("/wiki/context", json={"user_id": "u1", "contact_id": "c1"})
    data = res.json()
    assert "Взаимные упрёки" in data["history_context"]
    assert "Итог уборки" not in data["history_context"]
```

- [ ] **Step 2: Run** → FAIL. **Step 3: Implement in `api.py`:**

```python
class WikiContextRequest(BaseModel):
    user_id: str
    contact_id: str = ""
    session_slug: str = ""


# Pair-level folders that feed cross-session memory into the coach context.
# Rounds of OTHER sessions are deliberately excluded — their durable insights
# already live in these pair-level nodes.
PAIR_CONTEXT_FOLDERS = ("темы/", "соглашения/")


@app.post("/wiki/context")
async def wiki_context(req: WikiContextRequest):
    writer = WikiWriter(WIKI_BASE_PATH)

    profile_nodes = writer.read_all("user", req.user_id)
    persona_nodes = [n for n in profile_nodes if n["path"].endswith("/персона.md")]
    other_nodes = [n for n in profile_nodes if not n["path"].endswith("/персона.md")]
    wiki_context_str = _format_nodes_for_llm(persona_nodes + other_nodes)

    history_parts: list[str] = []
    if req.contact_id:
        all_project_nodes = writer.read_all("project", req.contact_id)
        rel_prefix = f"projects/{req.contact_id}/"
        for n in all_project_nodes:
            rel = n["path"].removeprefix(rel_prefix)
            is_current_session_round = (
                req.session_slug and rel.startswith(f"сессии/{req.session_slug}/"))
            is_pair_node = rel.startswith(PAIR_CONTEXT_FOLDERS)
            if is_current_session_round or is_pair_node:
                history_parts.append(_strip_frontmatter(n["content"]))
    history_context_str = "\n\n".join(history_parts)

    return {
        "wiki_context": wiki_context_str,
        "history_context": history_context_str,
    }
```

(`read_all` returns paths relative to the wiki base — `projects/c1/сессии/...` — hence the prefix strip.)

- [ ] **Step 4: Run** new tests + grep for other tests posting `relationship_id` to `/wiki/context` and update them. `python -m pytest tests/ -q` → all green.

- [ ] **Step 5: Commit:**

```bash
git add src/api.py tests/
git commit -m "feat(ai): coach context = current-session rounds + pair-level themes"
```

---

### Task B4: Summarizer prompt touch-up (round references)

**Files:**
- Modify: `src/agents/project_summarizer.py` (SYSTEM prompt only)
- Test: existing `tests/test_project_summarizer.py` (no behavior change — prompt text only; run to confirm no assertion pins the old wording)

- [ ] **Step 1:** In the SYSTEM prompt of `project_summarizer.py`, no structural change is needed (it doesn't reference round filenames), but ADD one line of context so extraction can use the topic:

```
The report belongs to a discussion topic (session). Prefer node bodies that
mention the topic explicitly when relevant.
```

and in `extract_project_nodes`, add `session_topic: str = ""` parameter, included in the prompt:

```python
prompt = (
    f"{catalog_part}"
    f"Partners: {name_a} and {name_b}\n"
    f"Topic: {session_topic}\n"
    f"Round: {round_number}\n"
    f"Shared mediation report:\n{shared_report}"
)
```

Caller in `api.py` (B1 already touched this function) passes `session_topic=req.session_topic`.

- [ ] **Step 2: Run full suite:** `python -m pytest tests/ -q` → green (fix any test constructing `extract_project_nodes` calls — the new param has a default, so likely none break).

- [ ] **Step 3: Commit:**

```bash
git add src/agents/project_summarizer.py src/api.py tests/
git commit -m "feat(ai): project extraction sees the session topic"
```

---

### Task B5: Full-suite verification + contract grep

- [ ] **Step 1:** `python -m pytest tests/ -q` → 100% green.

- [ ] **Step 2: Contract grep — no stragglers:**

```bash
grep -rn "relationship_id" src/ tests/ && echo "FAIL: stragglers" || echo "OK"
grep -rn "раунды" src/ && echo "FAIL: old round folder refs" || echo "OK"
```

Expected: OK twice (`раунды` may legitimately survive only inside human-language prompt prose if any — judge each hit; folder logic must be gone).

- [ ] **Step 3: Commit any leftovers fix.**
