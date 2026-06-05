# Round Decline + Session Resolution Summary Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let either participant decline a Waiting round, and generate an AI «Итог темы» (final report on the work done) when a session is resolved.

**Architecture:** Feature A is a new terminal `RoundStatus.Declined` + token-scoped endpoint. Feature B is a Hangfire job that collects the session's shared reports + closings, calls a new mediator-ai `/session/summary` agent (which also writes an `эволюция/` milestone wiki node), and stores the summary encrypted on the Session row. Spec: `docs/superpowers/specs/2026-06-05-round-decline-session-summary-design.md`.

**Tech Stack:** .NET 8 + EF Core + Hangfire, Python/FastAPI, React 18 + TS.

**Commands:** api: `cd mediator-api && dotnet test`; ai: `cd mediator-ai && .venv/bin/python -m pytest tests/ -q`; web: `cd mediator-web && npx tsc --noEmit && npx vitest run && npm run build`.

**Cross-service contract (deploy api+ai together):** `POST /session/summary` request fields below; milestone node folder `эволюция/`.

---

### Task 1: RoundStatus.Declined + decline endpoint (api)

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Models/Round.cs` (enum)
- Modify: `mediator-api/src/Mediator.Api/Services/IRoundService.cs`, `RoundService.cs`
- Modify: `mediator-api/src/Mediator.Api/Controllers/RoundsController.cs`
- Test: `mediator-api/tests/Mediator.Api.Tests/RoundServiceTests.cs`, `SessionServiceTests.cs`

- [ ] **Step 1: Write failing tests.** In `RoundServiceTests.cs` add (match the file's existing SQLite in-memory setup helpers):

```csharp
[Fact]
public async Task Decline_WaitingRound_SetsDeclined()
{
    // use the file's existing helper to create a round with participants
    var round = await CreateRoundAsync();   // adapt to the file's actual helper name
    var token = round.Participants.First().Token;
    var svc = Service();                    // adapt to the file's construction pattern

    var ok = await svc.DeclineAsync(token);

    Assert.True(ok);
    Assert.Equal(RoundStatus.Declined, (await Db.Rounds.FindAsync(round.Id))!.Status);
}

[Fact]
public async Task Decline_NonWaitingRound_Throws()
{
    var round = await CreateRoundAsync();
    round.Status = RoundStatus.ReportsReady;
    await Db.SaveChangesAsync();
    var token = round.Participants.First().Token;

    var ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => Service().DeclineAsync(token));
    Assert.Equal("round_not_waiting", ex.Message);
}

[Fact]
public async Task Decline_UnknownToken_ReturnsFalse()
{
    Assert.False(await Service().DeclineAsync(Guid.NewGuid()));
}
```

In `SessionServiceTests.cs` add — Declined must behave as terminal for the next-round gate:

```csharp
[Fact]
public async Task NextRound_AfterDeclined_IsAllowed()
{
    using var db = Db();
    var (a, _, c) = await Pair(db);
    var svc = new SessionService(db);
    var (session, round1) = await svc.CreateSessionAsync(c.Id, a.Id, "Уборка");
    round1.Status = RoundStatus.Declined;
    await db.SaveChangesAsync();

    var round2 = await svc.CreateNextRoundAsync(session.Id, a.Id);
    Assert.Equal(2, round2.RoundNumber);
}
```

- [ ] **Step 2:** Run: `dotnet test --filter "FullyQualifiedName~RoundServiceTests|FullyQualifiedName~SessionServiceTests"` → FAIL (DeclineAsync missing; Declined missing).

- [ ] **Step 3: Implement.**

`Round.cs` enum: `public enum RoundStatus { Waiting, Synthesizing, ReportsReady, JointSession, Agreed, Failed, Declined }` (append — string-stored, order-safe).

`IRoundService.cs` add: `Task<bool> DeclineAsync(Guid token);`

`RoundService.cs` add:

```csharp
// Either participant may decline: the invitee rejects the invitation, the
// initiator cancels their own round. Only Waiting rounds — after synthesis
// there are reports and declining is meaningless.
public async Task<bool> DeclineAsync(Guid token)
{
    var p = await _db.Participants.Include(p => p.Round)
        .FirstOrDefaultAsync(p => p.Token == token);
    if (p is null) return false;
    if (p.Round.Status != RoundStatus.Waiting)
        throw new InvalidOperationException("round_not_waiting");
    p.Round.Status = RoundStatus.Declined;
    await _db.SaveChangesAsync();
    return true;
}
```

`SessionService.cs` needs NO change (the `InProgress` array doesn't include Declined → gate opens automatically).

`RoundsController.cs` add:

```csharp
[HttpPost("{token}/decline")]
public async Task<IActionResult> Decline(Guid token)
{
    try
    {
        var found = await _rounds.DeclineAsync(token);
        return found ? NoContent() : NotFound();
    }
    catch (InvalidOperationException)
    {
        return Conflict(new { error = "round_not_waiting" });
    }
}
```

- [ ] **Step 4:** Run same filter → PASS. Full `dotnet test` → green.

- [ ] **Step 5: Commit:** `git add -A && git commit -m "feat(api): round decline — either participant, Waiting only"`

---

### Task 2: Session.ResolutionSummaryEncrypted + exposure (api)

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Models/Session.cs`
- Modify: `mediator-api/src/Mediator.Api/Controllers/SessionsController.cs` (GET), `ContactsController.cs` (sessions projection — the ContactPage reads from here)
- Create: migration `AddSessionResolutionSummary`
- Test: covered via Task 3's job test (storage) — controllers follow the codebase's untested-thin-controller pattern.

- [ ] **Step 1:** `Session.cs` add: `public string? ResolutionSummaryEncrypted { get; set; }` (below Status).

- [ ] **Step 2:** Migration: `cd mediator-api/src/Mediator.Api && dotnet ef migrations add AddSessionResolutionSummary` — verify it's a single AddColumn (nullable text), nothing else.

- [ ] **Step 3:** `SessionsController.Get` response gains `resolutionSummary`. Inject `IEncryptionService enc` into the constructor (field `_enc`), then in the `Ok(new {...})`:

```csharp
resolutionSummary = session.ResolutionSummaryEncrypted is null
    ? null : _enc.Decrypt(session.ResolutionSummaryEncrypted),
```

- [ ] **Step 4:** `ContactsController.Get` — the sessions SQL projection can't decrypt; select the ciphertext, then map in memory. Inject `IEncryptionService _enc`. Change `.ToListAsync()` result handling: add `resolutionSummaryEncrypted = s.ResolutionSummaryEncrypted` to the anonymous SQL projection, then after materialization wrap:

```csharp
var sessions = raw.Select(s => new
{
    s.sessionId, s.topic, s.status, s.createdAt, s.roundCount,
    s.lastActivityAt, s.currentRound, s.rounds,
    resolutionSummary = s.resolutionSummaryEncrypted is null
        ? null : _enc.Decrypt(s.resolutionSummaryEncrypted),
}).ToList();
```

(rename the query variable to `raw`; return `sessions` in the payload as before).

- [ ] **Step 5:** `dotnet build && dotnet test` → green. Commit: `git add -A && git commit -m "feat(api): session resolution summary storage + API exposure"`

---

### Task 3: Summary job + AiGateway method + enqueue on resolve (api)

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Services/IAiGatewayService.cs`, `AiGatewayService.cs`
- Modify: `mediator-api/src/Mediator.Api/Services/BackgroundJobs.cs`
- Modify: `mediator-api/src/Mediator.Api/Controllers/SessionsController.cs` (Resolve enqueues)
- Test: `mediator-api/tests/Mediator.Api.Tests/BackgroundJobsTests.cs`

- [ ] **Step 1: Write failing test** (follow the file's existing fake-gateway/fake-encryption pattern — read it first and adapt the fixture names):

```csharp
[Fact]
public async Task GenerateSessionSummary_CollectsRoundsInOrder_StoresEncrypted()
{
    // Arrange: contact + resolved session with two completed rounds:
    // round 1 Agreed (shared report + closing agreement), round 2 Agreed (shared report only),
    // plus one Declined round that must be SKIPPED.
    // Fake AI gateway records the call args and returns "ИТОГ".
    // Act:
    await jobs.GenerateSessionSummaryAsync(session.Id);
    // Assert:
    var saved = await db.Sessions.FindAsync(session.Id);
    Assert.Equal("ИТОГ", enc.Decrypt(saved!.ResolutionSummaryEncrypted!));
    Assert.Equal(new[] { 1, 2 }, fakeAi.LastSummaryRounds.Select(r => r.RoundNumber));
    Assert.Null(fakeAi.LastSummaryRounds[1].Closing);   // round 2 had no agreement
}

[Fact]
public async Task GenerateSessionSummary_AlreadyHasSummary_Skips()
{
    // session.ResolutionSummaryEncrypted pre-set → job returns without AI call
}
```

Write these as real code against the file's actual fixtures (the file already fakes `IAiGatewayService` for wiki tests — extend the fake with the new method + a `LastSummaryRounds` capture).

- [ ] **Step 2:** Run → FAIL (method missing).

- [ ] **Step 3: Implement.**

`IAiGatewayService.cs` add:

```csharp
Task<string> GetSessionSummaryAsync(Guid contactId, string sessionSlug, string topic,
    string nameA, string nameB, string genderA, string genderB,
    IReadOnlyList<(int RoundNumber, string SharedReport, string? Closing)> rounds);
```

`AiGatewayService.cs` implement (same idioms as UpdateSessionWikiAsync):

```csharp
public async Task<string> GetSessionSummaryAsync(Guid contactId, string sessionSlug, string topic,
    string nameA, string nameB, string genderA, string genderB,
    IReadOnlyList<(int RoundNumber, string SharedReport, string? Closing)> rounds)
{
    var body = JsonSerializer.Serialize(new
    {
        contact_id = contactId.ToString(),
        session_slug = sessionSlug,
        session_topic = topic,
        name_a = nameA,
        name_b = nameB,
        gender_a = genderA,
        gender_b = genderB,
        rounds = rounds.Select(r => new
        {
            round_number = r.RoundNumber,
            shared_report = r.SharedReport,
            closing = r.Closing ?? "",
        }),
    });
    var res = await _http.PostAsync($"{_baseUrl}/session/summary",
        new StringContent(body, Encoding.UTF8, "application/json"));
    res.EnsureSuccessStatusCode();
    var result = JsonSerializer.Deserialize<SessionSummaryResult>(
        await res.Content.ReadAsStringAsync(), _opts);
    return result?.Summary ?? "";
}
```

Add `public record SessionSummaryResult(string Summary);` next to the other result records (find where `WikiContextResult` etc. live — likely `IAiGatewayService.cs`).

`BackgroundJobs.cs` add:

```csharp
// «Итог темы» — final report across all the session's completed rounds.
// PRIVACY: built ONLY from shared artifacts (shared reports + closings);
// personal dialogs/reports never feed it. One summary per session, never
// regenerated. Args are IDs only (Hangfire stores args plaintext).
[AutomaticRetry(Attempts = 1)]
public async Task GenerateSessionSummaryAsync(Guid sessionId)
{
    var session = await _db.Sessions
        .Include(s => s.Contact).ThenInclude(c => c.UserA)
        .Include(s => s.Contact).ThenInclude(c => c.UserB)
        .Include(s => s.Rounds).ThenInclude(r => r.SharedOutput)
        .FirstOrDefaultAsync(s => s.Id == sessionId);
    if (session is null)
    {
        _log.LogWarning("session summary: session {SessionId} not found", sessionId);
        return;
    }
    if (session.ResolutionSummaryEncrypted is not null)
    {
        _log.LogInformation("session summary: {SessionId} already has one — skipping", sessionId);
        return;
    }

    var completed = session.Rounds
        .Where(r => r.Status is RoundStatus.ReportsReady
            or RoundStatus.JointSession or RoundStatus.Agreed)
        .OrderBy(r => r.RoundNumber)
        .ToList();
    if (completed.Count == 0)
    {
        _log.LogInformation("session summary: {SessionId} has no completed rounds — skipping", sessionId);
        return;
    }

    var roundIds = completed.Select(r => r.Id).ToList();
    var closings = await _db.Agreements
        .Where(a => roundIds.Contains(a.RoundId))
        .ToDictionaryAsync(a => a.RoundId, a => a.Text);

    var rounds = new List<(int, string, string?)>();
    foreach (var r in completed)
    {
        if (r.SharedOutput is null) continue;
        rounds.Add((r.RoundNumber,
            _enc.Decrypt(r.SharedOutput.SharedReportEncrypted),
            closings.TryGetValue(r.Id, out var closing) ? closing : null));
    }
    if (rounds.Count == 0) return;

    var contact = session.Contact;
    var summary = await _ai.GetSessionSummaryAsync(
        contact.Id, session.TopicSlug, session.Topic,
        contact.UserA.Name ?? "", contact.UserB?.Name ?? "",
        contact.UserA.Gender ?? "", contact.UserB?.Gender ?? "",
        rounds);
    if (string.IsNullOrWhiteSpace(summary))
        throw new InvalidOperationException("Session summary came back empty");

    session.ResolutionSummaryEncrypted = _enc.Encrypt(summary);
    await _db.SaveChangesAsync();
    _log.LogInformation("session summary: {SessionId} stored ({Len} chars)", sessionId, summary.Length);
}
```

`SessionsController.Resolve` — inject `Hangfire.IBackgroundJobClient _jobs` and after `await _sessions.ResolveAsync(id, UserId);`:

```csharp
// Best-effort follow-on: the resolve itself already succeeded.
try { _jobs.Enqueue<Services.BackgroundJobs>(j => j.GenerateSessionSummaryAsync(id)); }
catch (Exception) { /* summary can be re-enqueued via Hangfire if ever needed */ }
```

- [ ] **Step 4:** `dotnet test` → green. Commit: `git add -A && git commit -m "feat(api): session summary Hangfire job enqueued on resolve"`

---

### Task 4: session_summarizer agent (ai)

**Files:**
- Create: `mediator-ai/src/agents/session_summarizer.py`
- Test: `mediator-ai/tests/test_session_summarizer.py`

- [ ] **Step 1: Failing test:**

```python
from agents.session_summarizer import SYSTEM, _format_rounds


def test_system_prompt_has_all_seven_sections():
    for marker in ["С чего вы начали", "Путь", "Вклад каждого", "Новые навыки",
                   "договорённости", "раннего предупреждения", "закрытие"]:
        assert marker.lower() in SYSTEM.lower(), marker


def test_system_prompt_keeps_shared_only_privacy():
    assert "общих" in SYSTEM or "совместных" in SYSTEM


def test_format_rounds_orders_and_includes_closings():
    text = _format_rounds([
        {"round_number": 1, "shared_report": "отчёт-1", "closing": "итог-1"},
        {"round_number": 2, "shared_report": "отчёт-2", "closing": ""},
    ])
    assert text.index("Раунд 1") < text.index("Раунд 2")
    assert "итог-1" in text
    assert "отчёт-2" in text
```

- [ ] **Step 2:** Run: `.venv/bin/python -m pytest tests/test_session_summarizer.py -v` → FAIL (module missing).

- [ ] **Step 3: Implement** `src/agents/session_summarizer.py` (retry/timeout idioms copied from `report.py`; max_tokens 6000 — reasoning-model starvation rule):

```python
import asyncio
from llm import get_client, MODEL, TEMPERATURE
from log import get_logger

log = get_logger("session_summarizer")

SYSTEM = """Ты — опытный, бережный семейный психолог. Пара только что отметила тему
как решённую. Напиши финальный отчёт о проделанной работе — тёплый, честный,
конкретный, обращённый к обоим. Это самый важный документ темы: он закрепляет
достижение, присваивает успех самой паре (не тебе) и защищает от отката.

Структура (используй markdown-заголовки ##):

## С чего вы начали
Честный снимок исходной точки: цикл, в котором пара застряла в первом раунде.
Контраст «было → стало» — основа ощущения достижения.

## Путь
Как менялась динамика от раунда к раунду. Для темы из одного раунда — кратко,
что сдвинулось внутри него.

## Вклад каждого
Поимённо: что сделал каждый, чего это стоило. «{name_a}: ...», «{name_b}: ...».
Каждый должен увидеть, что его усилие замечено и названо при партнёре. Конкретные
поступки и слова, не общие комплименты.

## Ваши новые навыки как пары
Что у пары теперь есть как у команды: правила, различения, инструменты, которые
останутся после этой темы. Называй их так, как пара сама их называла.

## Ваши договорённости
Все договорённости темы в одном месте, конкретно и коротко.

## Сигналы раннего предупреждения
Как выглядит первый шаг старого цикла и что конкретно делать, когда он постучится.

## Тёплое закрытие
Короткий честный абзац признания пути. Без приторности.

Правила: пиши на русском; используй ТОЛЬКО материал из совместных (общих)
отчётов и итогов раундов ниже — это общий документ, личные материалы в него
не попадают. Имена участников: ровно {name_a} и {name_b}, никаких других.
Не выдумывай событий, которых нет в материалах.{gender_note}"""


def _gender_label(gender: str) -> str:
    g = gender.lower()
    return {"female": "женщина", "male": "мужчина"}.get(g, "")


def _format_rounds(rounds: list[dict]) -> str:
    parts = []
    for r in sorted(rounds, key=lambda x: x["round_number"]):
        block = f"=== Раунд {r['round_number']} ===\nСовместный отчёт:\n{r['shared_report']}"
        if r.get("closing"):
            block += f"\n\nИтог раунда:\n{r['closing']}"
        parts.append(block)
    return "\n\n".join(parts)


async def generate_session_summary(
    topic: str,
    name_a: str,
    name_b: str,
    gender_a: str,
    gender_b: str,
    rounds: list[dict],
) -> str:
    client = get_client()
    gender_note = ""
    labels = [f"{n} — {_gender_label(g)}" for n, g in ((name_a, gender_a), (name_b, gender_b))
              if _gender_label(g)]
    if labels:
        gender_note = " Грамматический род: " + ", ".join(labels) + "."
    system = (SYSTEM
              .replace("{name_a}", name_a or "Участник A")
              .replace("{name_b}", name_b or "Участник B")
              .replace("{gender_note}", gender_note))
    user_content = f"Тема: {topic}\n\nМатериалы раундов:\n{_format_rounds(rounds)}"

    for attempt in range(1, 4):
        try:
            response = await asyncio.wait_for(
                client.chat.completions.create(
                    model=MODEL, max_tokens=6000, temperature=TEMPERATURE,
                    messages=[
                        {"role": "system", "content": system},
                        {"role": "user", "content": user_content},
                    ]
                ), timeout=180)
            if response.choices:
                msg = response.choices[0].message
                text = msg.content or getattr(msg, "reasoning_content", None) or ""
                if text:
                    return text
                log.warning("session_summary attempt %d: empty content", attempt)
        except asyncio.TimeoutError:
            log.warning("session_summary attempt %d: timed out", attempt)
            continue
        except Exception as e:
            log.warning("session_summary attempt %d: %s: %s", attempt, type(e).__name__, e)
            continue
    log.error("session_summary: all attempts failed — returning empty")
    return ""
```

- [ ] **Step 4:** Run → PASS. Commit: `git add -A && git commit -m "feat(ai): session summarizer agent — final topic report, 7 sections"`

---

### Task 5: /session/summary endpoint + milestone node + эволюция in context (ai)

**Files:**
- Modify: `mediator-ai/src/api.py`
- Test: `mediator-ai/tests/test_session_summary_api.py` (new), `tests/test_wiki_context.py` (эволюция inclusion)

- [ ] **Step 1: Failing tests** (`tests/test_session_summary_api.py`; reuse the tmp_path/monkeypatch idiom from `test_wiki_context.py`):

```python
import pytest
from unittest.mock import AsyncMock, patch
from fastapi.testclient import TestClient


@pytest.fixture
def wiki_env(tmp_path, monkeypatch):
    monkeypatch.setattr("api.WIKI_BASE_PATH", str(tmp_path))
    proj = tmp_path / "projects" / "c1" / "сессии" / "поездка"
    proj.mkdir(parents=True)
    (proj / "поездка-раунд-01.md").write_text(
        "---\ntype: round\n---\n# Тема «Поездка» — раунд 1\nтело\n", encoding="utf-8")
    return tmp_path


def test_session_summary_returns_text_and_writes_milestone(wiki_env):
    from api import app
    client = TestClient(app)
    with patch("api.generate_session_summary",
               new=AsyncMock(return_value="## С чего вы начали\nИтоговый текст")):
        res = client.post("/session/summary", json={
            "contact_id": "c1", "session_slug": "поездка", "session_topic": "Поездка",
            "name_a": "Евгений", "name_b": "Ната", "gender_a": "male", "gender_b": "female",
            "rounds": [{"round_number": 1, "shared_report": "отчёт", "closing": "итог"}],
        })
    assert res.status_code == 200
    assert "Итоговый текст" in res.json()["summary"]

    milestone = wiki_env / "projects" / "c1" / "эволюция" / "решена-поездка.md"
    assert milestone.exists()
    content = milestone.read_text(encoding="utf-8")
    assert "type: milestone" in content
    assert "[[поездка-раунд-01]]" in content      # links to the session's rounds


def test_session_summary_empty_slug_400(wiki_env):
    from api import app
    client = TestClient(app)
    res = client.post("/session/summary", json={
        "contact_id": "c1", "session_slug": "", "session_topic": "x",
        "name_a": "", "name_b": "", "rounds": []})
    assert res.status_code == 400
```

In `tests/test_wiki_context.py` extend the fixture with `(proj / "эволюция").mkdir()` + `(proj / "эволюция" / "решена-уборка.md").write_text("---\ntype: milestone\n---\n# Решена тема «Уборка»\nВеха уборки\n", ...)` and assert in both scoping tests: `assert "Веха уборки" in data["history_context"]`.

- [ ] **Step 2:** Run both files → FAIL.

- [ ] **Step 3: Implement in `api.py`.**

Import: `from agents.session_summarizer import generate_session_summary`.

`PAIR_CONTEXT_FOLDERS = ("темы/", "соглашения/", "эволюция/")` — update the constant and its comment (milestones = «эта тема уже решена, вот как» — valuable cross-topic coach context).

Models + endpoint:

```python
class SummaryRound(BaseModel):
    round_number: int
    shared_report: str
    closing: str = ""


class SessionSummaryRequest(BaseModel):
    contact_id: str
    session_slug: str
    session_topic: str
    name_a: str = ""
    name_b: str = ""
    gender_a: str = ""
    gender_b: str = ""
    rounds: list[SummaryRound]


@app.post("/session/summary")
async def session_summary(req: SessionSummaryRequest):
    if not req.session_slug.strip():
        raise HTTPException(status_code=400, detail="session_slug is required")
    log.info("session/summary: contact=%s slug=%s rounds=%d",
             req.contact_id, req.session_slug, len(req.rounds))

    summary = await generate_session_summary(
        topic=req.session_topic,
        name_a=req.name_a, name_b=req.name_b,
        gender_a=req.gender_a, gender_b=req.gender_b,
        rounds=[r.model_dump() for r in req.rounds],
    )
    if not summary:
        raise HTTPException(status_code=502, detail="summary generation failed")

    # Milestone node: the resolved topic becomes a веха in the pair wiki,
    # linked to its rounds — future coaching sees "this was already resolved".
    writer = WikiWriter(WIKI_BASE_PATH)
    round_stems = sorted(
        e["filename_no_ext"] for e in writer.list_catalog("project", req.contact_id)
        if e["folder"] == f"сессии/{req.session_slug}"
    )
    condensed = " ".join(summary.split())[:500]
    writer.write(WikiNode(
        owner_type="project",
        owner_id=req.contact_id,
        folder="эволюция",
        filename=f"решена-{req.session_slug}.md",
        title=f"Решена тема «{req.session_topic}»",
        node_type="milestone",
        tags=["веха", req.session_slug],
        confidence=1.0,
        body=condensed,
        links=round_stems,
    ))
    log.info("session/summary done: %d chars, %d round links", len(summary), len(round_stems))
    return {"summary": summary}
```

- [ ] **Step 4:** Run: `.venv/bin/python -m pytest tests/ -q` → all green (fix any context-test fallout).

- [ ] **Step 5: Commit:** `git add -A && git commit -m "feat(ai): /session/summary endpoint — final report + эволюция milestone node in coach context"`

---

### Task 6: Web — decline button + «Итог темы» block

**Files:**
- Modify: `mediator-web/src/api/client.ts`
- Modify: `mediator-web/src/pages/ContactPage.tsx`
- Test: `mediator-web/tests/ContactPage.test.tsx`

- [ ] **Step 1: client.ts.** Add to the Rounds section:

```typescript
declineRound: (token: string) =>
  req(`/api/rounds/${token}/decline`, { method: 'POST' }),
```

`SessionSummary` interface gains: `resolutionSummary: string | null`.

- [ ] **Step 2: Failing tests** in `tests/ContactPage.test.tsx` (extend existing mock setup; add `declineRound: vi.fn()` to the api mock):

```tsx
it('waiting round shows decline button; confirm declines', async () => {
  vi.spyOn(window, 'confirm').mockReturnValue(true)
  mocked.getContact.mockResolvedValue({
    contactId: 'c1', otherName: 'Эдуард', status: 'Active', inviteToken: null,
    sessions: [{
      sessionId: 's1', topic: 'Уборка', status: 'Active', createdAt: '2026-06-05',
      roundCount: 1, lastActivityAt: '2026-06-05', resolutionSummary: null,
      currentRound: { roundId: 'r1', roundNumber: 1, status: 'Waiting', myToken: 'tok', startedByMe: false },
      rounds: [{ roundId: 'r1', roundNumber: 1, status: 'Waiting', createdAt: '2026-06-05', myToken: 'tok' }],
    }],
  })
  renderAt('c1')
  await waitFor(() => expect(screen.getByText(/отказаться/i)).toBeInTheDocument())
  await userEvent.click(screen.getByText(/отказаться/i))
  await waitFor(() => expect(mocked.declineRound).toHaveBeenCalledWith('tok'))
})

it('resolved session shows итог темы when present and готовится when null', async () => {
  mocked.getContact.mockResolvedValue({
    contactId: 'c1', otherName: 'Эдуард', status: 'Active', inviteToken: null,
    sessions: [
      { sessionId: 's1', topic: 'Уборка', status: 'Resolved', createdAt: '2026-06-05',
        roundCount: 1, lastActivityAt: '2026-06-05', currentRound: null, rounds: [],
        resolutionSummary: '## С чего вы начали\nТекст итога' },
      { sessionId: 's2', topic: 'Отпуск', status: 'Resolved', createdAt: '2026-06-05',
        roundCount: 1, lastActivityAt: '2026-06-05', currentRound: null, rounds: [],
        resolutionSummary: null },
    ],
  })
  renderAt('c1')
  await waitFor(() => expect(screen.getByText(/итог темы/i)).toBeInTheDocument())
  expect(screen.getByText(/готовится/i)).toBeInTheDocument()
})
```

Existing ContactPage tests' session fixtures gain `resolutionSummary: null` (TS requires the field).

- [ ] **Step 3:** Run → FAIL. **Step 4: Implement in `ContactPage.tsx`:**

In `SessionCard` props add `onDecline: (token: string) => void`. In the current-round block (`cur && canContinue`), under the Продолжить/Присоединиться link, for Waiting rounds:

```tsx
{cur.status === 'Waiting' && (
  <button
    onClick={() => onDecline(cur.myToken!)}
    className="text-xs text-slate-400 hover:text-red-500 transition-colors"
  >
    Отказаться
  </button>
)}
```

(place it inside the flex container so it sits quietly under/beside the primary action; adjust the container to `flex-col items-end gap-1` on the right side if needed).

Add `Declined: 'Отклонён'` to `ROUND_STATUS_LABEL`. In the round-history list, widen the filter to show declined rounds without a results link:

```tsx
{session.rounds.filter(r => r.status === 'Agreed' || r.status === 'Declined').map(r => (
  <div key={r.roundId} className="flex items-center justify-between text-sm py-1.5 px-3 bg-slate-50 rounded-xl">
    <span className="text-slate-600">
      Раунд {r.roundNumber} · {r.status === 'Agreed' ? 'завершён' : 'отклонён'}
    </span>
    {r.status === 'Agreed' && r.myToken && (
      <Link to={`/round/${r.myToken}/results`} className="text-blue-600 hover:text-blue-700 font-medium text-xs">
        Итоги раунда →
      </Link>
    )}
  </div>
))}
```

«Итог темы» block at the bottom of `SessionCard` for resolved sessions (import `Markdown from '../components/Markdown'`):

```tsx
{session.status === 'Resolved' && (
  session.resolutionSummary ? (
    <details className="bg-green-50/50 rounded-2xl px-4 py-3">
      <summary className="text-sm font-medium text-green-700 cursor-pointer">Итог темы</summary>
      <div className="mt-2 text-sm text-slate-600 leading-relaxed">
        <Markdown>{session.resolutionSummary}</Markdown>
      </div>
    </details>
  ) : (
    <p className="text-xs text-slate-400">Итог темы готовится…</p>
  )
)}
```

In `ContactPage` component:

```tsx
async function handleDecline(token: string) {
  if (!window.confirm(`Отказаться от этого раунда? ${name} увидит, что раунд отклонён. Уже написанное в коучинге будет закрыто.`)) return
  try { await api.declineRound(token) } catch { /* refresh syncs state */ }
  refresh()
}
```

pass `onDecline={handleDecline}` to `SessionCard`. Add a refresh interval for pending summaries:

```tsx
// A resolved session without a summary means the Hangfire job is still running —
// poll lazily until it lands.
useEffect(() => {
  if (!contact?.sessions.some(s => s.status === 'Resolved' && !s.resolutionSummary)) return
  const t = setInterval(refresh, 10000)
  return () => clearInterval(t)
}, [contact])
```

- [ ] **Step 5:** `npx tsc --noEmit && npx vitest run && npm run build` → green. Commit: `git add -A && git commit -m "feat(web): decline round button + итог темы block on resolved sessions"`

---

### Task 7: Full gates + contract check

- [ ] **Step 1:** All three suites: api `dotnet test`, ai `.venv/bin/python -m pytest tests/ -q`, web `npx tsc --noEmit && npx vitest run && npm run build`.
- [ ] **Step 2:** Contract eyeball: `AiGatewayService.GetSessionSummaryAsync` JSON fields ↔ `SessionSummaryRequest` pydantic (contact_id, session_slug, session_topic, name_a/b, gender_a/b, rounds[].round_number/shared_report/closing) — exact match.
- [ ] **Step 3:** Commit any stragglers.
