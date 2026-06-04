# Hangfire Background Jobs Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Move synthesis, session wiki updates, and wiki rebuild into persistent Hangfire background jobs so they survive redeploys, get retries, and never time out at nginx.

**Architecture:** Hangfire with PostgreSQL storage (existing DB, auto-created `hangfire` schema). One `BackgroundJobs` class with three job methods receiving only IDs (privacy: Hangfire stores arguments in plaintext). Controllers enqueue via `IBackgroundJobClient` instead of `Task.Run` / synchronous execution. Rebuild endpoint returns `202 Accepted` immediately.

**Tech Stack:** .NET 8, Hangfire.AspNetCore 1.8.*, Hangfire.PostgreSql 1.20.*, Moq + xUnit + Sqlite in-memory (existing test style), React/TS frontend.

**Spec:** `docs/superpowers/specs/2026-06-04-hangfire-background-jobs-design.md`

**Branch:** `feat/hangfire-background-jobs` (already created and checked out)

---

### Task 1: Add Hangfire packages

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Mediator.Api.csproj`

- [ ] **Step 1: Add package references**

In `mediator-api/src/Mediator.Api/Mediator.Api.csproj`, add inside the existing `<ItemGroup>` (after the Npgsql line):

```xml
    <PackageReference Include="Hangfire.AspNetCore" Version="1.8.*" />
    <PackageReference Include="Hangfire.PostgreSql" Version="1.20.*" />
```

- [ ] **Step 2: Verify it restores and builds**

Run: `dotnet build mediator-api/src/Mediator.Api/Mediator.Api.csproj`
Expected: Build succeeded, 0 errors.

- [ ] **Step 3: Commit**

```bash
git add mediator-api/src/Mediator.Api/Mediator.Api.csproj
git commit -m "feat(api): add Hangfire + PostgreSQL storage packages"
```

(Run git commands from the repo root `/home/yevhenbal/github/mediator` — relative paths in `git add` resolve from cwd.)

---

### Task 2: BackgroundJobs class with three job methods (TDD)

**Files:**
- Create: `mediator-api/src/Mediator.Api/Services/BackgroundJobs.cs`
- Test: `mediator-api/tests/Mediator.Api.Tests/BackgroundJobsTests.cs`

**Context:** This class receives the logic currently living in `CoachingController.RunSynthesisAsync` (private static, lines ~127-216 of `CoachingController.cs`) and `WikiController.Rebuild` (lines ~49-137 of `WikiController.cs`). Hangfire creates a DI scope per job execution, so the class takes normal scoped constructor dependencies — no manual `IServiceScopeFactory`. Controllers are rewired in Tasks 4-5; this task only creates the class + tests, nothing calls it yet.

Key models (for test setup): `Session { Id, Status, RoundNumber, RelationshipId?, Participants, SharedOutput? }`, `Participant { Id, SessionId, Token, DisplayName, CoachingDialogEncrypted?, PersonalReportEncrypted?, UserId?, ... }` (encrypted fields are **strings**, base64), `SharedOutput { Id, SessionId, SharedReportEncrypted, CommonThemesJson }`, `Relationship { Id, InitiatorId, PartnerId?, InviteToken, InviteExpiresAt, Status }`, `User { Id, EmailHash, Name?, Gender? }`. Sqlite enforces FKs, so a session with a `RelationshipId` needs real `User` + `Relationship` rows.

- [ ] **Step 1: Write the failing tests**

Create `mediator-api/tests/Mediator.Api.Tests/BackgroundJobsTests.cs`:

```csharp
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Mediator.Api.Data;
using Mediator.Api.Hubs;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Mediator.Api.Tests;

public class BackgroundJobsTests
{
    private static AppDbContext MakeDb()
    {
        var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite("Data Source=:memory:")
                .Options);
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
        return db;
    }

    private static (BackgroundJobs Jobs, Mock<IAiGatewayService> Ai, Mock<IEncryptionService> Enc,
        Mock<IClientProxy> Proxy, Mock<IBackgroundJobClient> Client)
        MakeSut(AppDbContext db, string wikiBasePath = "/tmp/bj-test-wiki")
    {
        var ai = new Mock<IAiGatewayService>();
        var enc = new Mock<IEncryptionService>();
        var proxy = new Mock<IClientProxy>();
        var clients = new Mock<IHubClients>();
        clients.Setup(c => c.Group(It.IsAny<string>())).Returns(proxy.Object);
        var hub = new Mock<IHubContext<SessionHub>>();
        hub.Setup(h => h.Clients).Returns(clients.Object);
        var jobClient = new Mock<IBackgroundJobClient>();
        var config = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["WikiBasePath"] = wikiBasePath }).Build();

        var jobs = new BackgroundJobs(new SessionService(db), ai.Object, enc.Object, db,
            hub.Object, jobClient.Object, config, NullLogger<BackgroundJobs>.Instance);
        return (jobs, ai, enc, proxy, jobClient);
    }

    // Inserts users + relationship + one completed session with two participants
    // and a shared output. Tokens are fixed so OrderBy(Token) puts "A" first.
    private static Session SeedCompletedSession(AppDbContext db)
    {
        var userA = new User { EmailHash = "a" };
        var userB = new User { EmailHash = "b" };
        db.Users.AddRange(userA, userB);
        var rel = new Relationship
        {
            InitiatorId = userA.Id, PartnerId = userB.Id,
            Status = RelationshipStatus.Active, InviteExpiresAt = DateTime.UtcNow,
        };
        db.Relationships.Add(rel);
        var session = new Session { RelationshipId = rel.Id, Status = SessionStatus.ReportsReady, RoundNumber = 1 };
        session.Participants.Add(new Participant
        {
            SessionId = session.Id, UserId = userA.Id, DisplayName = "A",
            Token = Guid.Parse("00000000-0000-0000-0000-000000000001"),
            PersonalReportEncrypted = "encA",
        });
        session.Participants.Add(new Participant
        {
            SessionId = session.Id, UserId = userB.Id, DisplayName = "B",
            Token = Guid.Parse("00000000-0000-0000-0000-000000000002"),
            PersonalReportEncrypted = "encB",
        });
        session.SharedOutput = new SharedOutput { SessionId = session.Id, SharedReportEncrypted = "encS" };
        db.Sessions.Add(session);
        db.SaveChanges();
        return session;
    }

    [Fact]
    public async Task UpdateSessionWiki_NoRelationship_SkipsAiCall()
    {
        using var db = MakeDb();
        var session = new Session { Status = SessionStatus.ReportsReady };
        db.Sessions.Add(session);
        db.SaveChanges();
        var (jobs, ai, _, _, _) = MakeSut(db);

        await jobs.UpdateSessionWikiAsync(session.Id);

        ai.Verify(a => a.UpdateSessionWikiAsync(It.IsAny<Guid>(), It.IsAny<int>(),
            It.IsAny<IEnumerable<(Guid, string, string)>>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateSessionWiki_FullData_CallsAiWithDecryptedReports()
    {
        using var db = MakeDb();
        var session = SeedCompletedSession(db);
        var (jobs, ai, enc, _, _) = MakeSut(db);
        enc.Setup(e => e.Decrypt("encA")).Returns("plainA");
        enc.Setup(e => e.Decrypt("encB")).Returns("plainB");
        enc.Setup(e => e.Decrypt("encS")).Returns("plainS");

        await jobs.UpdateSessionWikiAsync(session.Id);

        ai.Verify(a => a.UpdateSessionWikiAsync(session.RelationshipId!.Value, 1,
            It.Is<IEnumerable<(Guid, string, string)>>(p =>
                p.Count() == 2 &&
                p.First().Item3 == "plainA" && p.Last().Item3 == "plainB"),
            "plainS", "A", "B"), Times.Once);
    }

    [Fact]
    public async Task UpdateSessionWiki_UnknownSession_NoThrow()
    {
        using var db = MakeDb();
        var (jobs, ai, _, _, _) = MakeSut(db);

        await jobs.UpdateSessionWikiAsync(Guid.NewGuid());

        ai.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RebuildWiki_NoSessions_NoAiCalls()
    {
        using var db = MakeDb();
        var (jobs, ai, _, _, _) = MakeSut(db);

        await jobs.RebuildWikiAsync(Guid.NewGuid());

        ai.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RunSynthesis_MissingDialogs_SendsSynthesisFailed()
    {
        using var db = MakeDb();
        var session = SeedCompletedSession(db); // participants have no CoachingDialogEncrypted
        var (jobs, ai, _, proxy, _) = MakeSut(db);

        await jobs.RunSynthesisAsync(session.Id, null);

        proxy.Verify(p => p.SendCoreAsync("SynthesisFailed",
            It.IsAny<object?[]>(), It.IsAny<CancellationToken>()), Times.AtLeast(2));
        ai.Verify(a => a.SynthesizeAsync(It.IsAny<List<object>>(), It.IsAny<List<object>>(),
            It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }
}
```

(The `Verify` signatures match `IAiGatewayService` exactly: `SynthesizeAsync(List<object>, List<object>, string, string)` and `UpdateSessionWikiAsync(Guid, int, IEnumerable<(Guid, string, string)>, string, string, string)`.)

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test mediator-api --filter BackgroundJobsTests`
Expected: FAIL — compile error, `BackgroundJobs` does not exist.

- [ ] **Step 3: Implement BackgroundJobs**

Create `mediator-api/src/Mediator.Api/Services/BackgroundJobs.cs`:

```csharp
using System.Text.Json;
using Hangfire;
using Hangfire.Server;
using Mediator.Api.Data;
using Mediator.Api.Hubs;
using Mediator.Api.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Services;

// Hangfire job methods. Hangfire creates a DI scope per execution, so plain
// scoped constructor injection works — no manual IServiceScopeFactory.
// PRIVACY RULE: job arguments are IDs only. Hangfire serializes arguments to
// Postgres in plaintext; reports/dialogs stay encrypted in our own tables and
// are read + decrypted inside the job.
public class BackgroundJobs
{
    private readonly ISessionService _sessions;
    private readonly IAiGatewayService _ai;
    private readonly IEncryptionService _enc;
    private readonly AppDbContext _db;
    private readonly IHubContext<SessionHub> _hub;
    private readonly IBackgroundJobClient _jobs;
    private readonly string _wikiBasePath;
    private readonly ILogger<BackgroundJobs> _log;

    public BackgroundJobs(ISessionService sessions, IAiGatewayService ai,
        IEncryptionService enc, AppDbContext db, IHubContext<SessionHub> hub,
        IBackgroundJobClient jobs, IConfiguration config, ILogger<BackgroundJobs> log)
    {
        _sessions = sessions; _ai = ai; _enc = enc; _db = db; _hub = hub; _jobs = jobs;
        _wikiBasePath = config["WikiBasePath"] ?? "/data/wikis";
        _log = log;
    }

    // One automatic retry: LLM calls are expensive, one re-run covers transient
    // failures. SynthesisFailed is only sent on the FINAL attempt so the
    // frontend keeps its spinner while a retry is pending.
    [AutomaticRetry(Attempts = 1)]
    public async Task RunSynthesisAsync(Guid sessionId, PerformContext? context)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            _log.LogInformation("synthesis START for session {SessionId}", sessionId);
            var session = await _sessions.GetSessionWithParticipantsAsync(sessionId);
            // Sort by Token for deterministic A/B assignment regardless of EF load order
            var parts = session.Participants.OrderBy(p => p.Token).ToList();

            if (parts[0].CoachingDialogEncrypted is null || parts[1].CoachingDialogEncrypted is null)
            {
                // Data won't appear by itself — notify and return WITHOUT throwing
                // (no point retrying).
                _log.LogError("synthesis ABORTED for session {SessionId}: missing dialog data", sessionId);
                foreach (var participant in session.Participants)
                    await _hub.Clients.Group(participant.Token.ToString()).SendAsync("SynthesisFailed");
                return;
            }

            var tokenA = parts[0].Token;
            var tokenB = parts[1].Token;
            var nameA = parts[0].DisplayName;
            var nameB = parts[1].DisplayName;
            var dialogA = JsonSerializer.Deserialize<List<object>>(
                _enc.Decrypt(parts[0].CoachingDialogEncrypted!))!;
            var dialogB = JsonSerializer.Deserialize<List<object>>(
                _enc.Decrypt(parts[1].CoachingDialogEncrypted!))!;

            _log.LogInformation("synthesis calling AI for session {SessionId} (A={A} msgs, B={B} msgs)",
                sessionId, dialogA.Count, dialogB.Count);
            var result = await _ai.SynthesizeAsync(dialogA, dialogB, nameA, nameB);

            if (string.IsNullOrEmpty(result.ReportA) || string.IsNullOrEmpty(result.ReportB) || string.IsNullOrEmpty(result.SharedReport))
                throw new InvalidOperationException("Synthesis returned empty reports");

            await _sessions.SaveReportsAsync(sessionId,
                tokenA, _enc.Encrypt(result.ReportA),
                tokenB, _enc.Encrypt(result.ReportB),
                _enc.Encrypt(result.SharedReport),
                result.CommonThemesJson);

            // Wiki update is a SEPARATE job: a failed wiki linker must not re-run
            // the expensive synthesis. The job re-reads the just-saved reports.
            if (session.RelationshipId.HasValue &&
                parts[0].UserId.HasValue && parts[1].UserId.HasValue)
            {
                _jobs.Enqueue<BackgroundJobs>(j => j.UpdateSessionWikiAsync(sessionId));
            }

            _log.LogInformation("synthesis DONE for session {SessionId} in {Sec:0.0}s — reports saved",
                sessionId, sw.Elapsed.TotalSeconds);
            foreach (var participant in session.Participants)
                await _hub.Clients.Group(participant.Token.ToString()).SendAsync("ReportsReady");
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "synthesis FAILED for session {SessionId} after {Sec:0.0}s",
                sessionId, sw.Elapsed.TotalSeconds);
            // RetryCount is absent (0) on the first execution and >= 1 on retry
            // executions; with Attempts = 1 a failure at RetryCount >= 1 is final.
            // Null context (unit tests / direct calls) counts as final.
            var retryCount = context is null ? int.MaxValue : context.GetJobParameter<int>("RetryCount");
            if (retryCount >= 1)
            {
                try
                {
                    await _sessions.MarkFailedAsync(sessionId);
                    var errSession = await _sessions.GetSessionWithParticipantsAsync(sessionId);
                    foreach (var participant in errSession.Participants)
                        await _hub.Clients.Group(participant.Token.ToString()).SendAsync("SynthesisFailed");
                }
                catch (Exception notifyEx)
                {
                    _log.LogError(notifyEx, "synthesis failure-notification error for session {SessionId}", sessionId);
                }
            }
            throw; // let Hangfire record the failure and schedule the retry
        }
    }

    // Best-effort, no user-facing notification (same as the old fire-and-forget).
    // Failures land in logs and Hangfire's failed set.
    [AutomaticRetry(Attempts = 2)]
    public async Task UpdateSessionWikiAsync(Guid sessionId)
    {
        var session = await _db.Sessions
            .Include(s => s.Participants)
            .Include(s => s.SharedOutput)
            .FirstOrDefaultAsync(s => s.Id == sessionId);
        if (session is null)
        {
            _log.LogWarning("wiki update: session {SessionId} not found", sessionId);
            return;
        }

        var parts = session.Participants.OrderBy(p => p.Token).ToList();
        if (session.RelationshipId is null || parts.Count < 2 ||
            !parts[0].UserId.HasValue || !parts[1].UserId.HasValue ||
            session.SharedOutput is null ||
            parts[0].PersonalReportEncrypted is null || parts[1].PersonalReportEncrypted is null)
        {
            _log.LogInformation("wiki update: session {SessionId} not eligible (anonymous or incomplete) — skipping", sessionId);
            return;
        }

        var reportA = _enc.Decrypt(parts[0].PersonalReportEncrypted!);
        var reportB = _enc.Decrypt(parts[1].PersonalReportEncrypted!);
        var shared = _enc.Decrypt(session.SharedOutput.SharedReportEncrypted);

        await _ai.UpdateSessionWikiAsync(session.RelationshipId.Value, session.RoundNumber,
            new[]
            {
                (parts[0].UserId!.Value, parts[0].DisplayName, reportA),
                (parts[1].UserId!.Value, parts[1].DisplayName, reportB),
            },
            shared, parts[0].DisplayName, parts[1].DisplayName);
        _log.LogInformation("wiki update: session {SessionId} round {Round} OK", sessionId, session.RoundNumber);
    }

    // No auto-retry: wipe+replay is idempotent and the user re-triggers it with
    // the button. DisableConcurrentExecution serializes overlapping rebuilds.
    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public async Task RebuildWikiAsync(Guid userId)
    {
        // Search by participant userId directly — works even if relationship is archived.
        var sessions = await _db.Sessions
            .Include(s => s.Participants).ThenInclude(p => p.User)
            .Include(s => s.SharedOutput)
            .Where(s => s.RelationshipId != null &&
                        s.Participants.Any(p => p.UserId == userId) &&
                        (s.Status == SessionStatus.ReportsReady ||
                         s.Status == SessionStatus.JointSession ||
                         s.Status == SessionStatus.Agreed))
            .OrderBy(s => s.RoundNumber)
            .ToListAsync();

        if (sessions.Count == 0)
        {
            _log.LogInformation("wiki rebuild: no completed sessions for user {UserId}", userId);
            return;
        }

        // Wipe before replay so stale nodes from the old pipeline don't survive.
        // The replay rewrites BOTH participants' nodes, so wipe every
        // participant's user dir — not just the caller's — or the partner's
        // wiki accumulates stale duplicates.
        var userIds = sessions
            .SelectMany(s => s.Participants)
            .Where(p => p.UserId is not null)
            .Select(p => p.UserId!.Value)
            .Distinct()
            .ToList();
        foreach (var uid in userIds)
        {
            var userDir = Path.Combine(_wikiBasePath, "users", uid.ToString());
            if (Directory.Exists(userDir))
                Directory.Delete(userDir, recursive: true);
        }
        var relIds = sessions.Select(s => s.RelationshipId!.Value).Distinct().ToList();
        foreach (var relId in relIds)
        {
            var projDir = Path.Combine(_wikiBasePath, "projects", relId.ToString());
            if (Directory.Exists(projDir))
                Directory.Delete(projDir, recursive: true);
        }
        _log.LogInformation("wiki rebuild: wiped {UserCount} user dir(s) and {ProjectCount} project dir(s)",
            userIds.Count, relIds.Count);

        int rebuilt = 0;
        foreach (var session in sessions)
        {
            var parts = session.Participants.OrderBy(p => p.Token).ToList();
            if (parts.Count < 2) continue;

            var sharedOutput = session.SharedOutput;
            if (sharedOutput is null) continue;

            try
            {
                var encA = parts[0].PersonalReportEncrypted;
                var encB = parts[1].PersonalReportEncrypted;
                var reportA = encA is not null ? _enc.Decrypt(encA) : string.Empty;
                var reportB = encB is not null ? _enc.Decrypt(encB) : string.Empty;
                var sharedReport = _enc.Decrypt(sharedOutput.SharedReportEncrypted);

                if (string.IsNullOrWhiteSpace(reportA) || string.IsNullOrWhiteSpace(sharedReport))
                    continue;

                var nameA = parts[0].DisplayName;
                var nameB = parts[1].DisplayName;

                await _ai.UpdateSessionWikiAsync(
                    session.RelationshipId!.Value,
                    session.RoundNumber,
                    new[]
                    {
                        (parts[0].UserId ?? Guid.Empty, nameA, reportA),
                        (parts[1].UserId ?? Guid.Empty, nameB, reportB),
                    },
                    sharedReport,
                    nameA,
                    nameB);

                rebuilt++;
                _log.LogInformation("wiki rebuild: session {SessionId} round {Round} OK", session.Id, session.RoundNumber);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "wiki rebuild: session {SessionId} round {Round} FAILED", session.Id, session.RoundNumber);
            }
        }

        _log.LogInformation("wiki rebuild: done — {Rebuilt}/{Total} sessions replayed", rebuilt, sessions.Count);
    }
}
```

Note: `RunSynthesisAsync` is a near-verbatim port of `CoachingController.RunSynthesisAsync`; `RebuildWikiAsync` of `WikiController.Rebuild`'s wipe+replay. If field names differ from the originals, the originals win — preserve behavior exactly except for the documented changes (retry-aware failure notification, wiki update as separate job).

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test mediator-api --filter BackgroundJobsTests`
Expected: 5/5 PASS.

- [ ] **Step 5: Run the full API test suite (no regressions)**

Run: `dotnet test mediator-api`
Expected: all tests pass.

- [ ] **Step 6: Commit**

```bash
git add mediator-api/src/Mediator.Api/Services/BackgroundJobs.cs mediator-api/tests/Mediator.Api.Tests/BackgroundJobsTests.cs
git commit -m "feat(api): BackgroundJobs class — synthesis, wiki update, rebuild as Hangfire jobs"
```

---

### Task 3: Wire Hangfire into Program.cs

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Program.cs`

- [ ] **Step 1: Add Hangfire configuration**

In `Program.cs`:

Add to the `using` block at the top:

```csharp
using Hangfire;
using Hangfire.PostgreSql;
```

After the `AddDbContext` registration (line ~12), add:

```csharp
// Persistent background jobs (synthesis, wiki updates, rebuild) in the existing
// Postgres — Hangfire creates its own "hangfire" schema on first start.
// Interrupted jobs are re-queued after a redeploy.
builder.Services.AddHangfire(cfg => cfg
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(o => o.UseNpgsqlConnection(
        builder.Configuration.GetConnectionString("DefaultConnection"))));
// WorkerCount = 2: a long wiki rebuild must not block a live couple's synthesis.
builder.Services.AddHangfireServer(o => o.WorkerCount = 2);
builder.Services.AddScoped<BackgroundJobs>();
```

After `app.UseAuthorization();` (before `app.MapGet("/health", ...)`), add:

```csharp
// Job dashboard is dev-only; production diagnostics = logs.
if (app.Environment.IsDevelopment())
    app.UseHangfireDashboard("/hangfire");
```

- [ ] **Step 2: Build and run the full suite**

Run: `dotnet build mediator-api/src/Mediator.Api/Mediator.Api.csproj && dotnet test mediator-api`
Expected: build OK, all tests pass (tests construct services directly and never boot `Program`, so no Postgres needed).

- [ ] **Step 3: Commit**

```bash
git add mediator-api/src/Mediator.Api/Program.cs
git commit -m "feat(api): wire Hangfire server + dev dashboard into Program.cs"
```

---

### Task 4: CoachingController enqueues synthesis instead of Task.Run

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Controllers/CoachingController.cs`

- [ ] **Step 1: Rewire the controller**

1. Add `using Hangfire;` to the usings.
2. Replace the `IServiceScopeFactory _scopes` field and constructor parameter with `IBackgroundJobClient _jobs`:

```csharp
    private readonly ISessionService _sessions;
    private readonly IAiGatewayService _ai;
    private readonly IEncryptionService _enc;
    private readonly IHubContext<SessionHub> _hub;
    private readonly IBackgroundJobClient _jobs;
    private readonly ILogger<CoachingController> _log;

    public CoachingController(ISessionService sessions, IAiGatewayService ai,
        IEncryptionService enc, IHubContext<SessionHub> hub, IBackgroundJobClient jobs,
        ILogger<CoachingController> log)
    {
        _sessions = sessions; _ai = ai; _enc = enc; _hub = hub; _jobs = jobs; _log = log;
    }
```

3. In `MarkReady`, replace:

```csharp
            var sessionId = p.SessionId;
            _ = Task.Run(() => RunSynthesisAsync(sessionId, _scopes, _hub));
```

with:

```csharp
            var sessionId = p.SessionId;
            _jobs.Enqueue<BackgroundJobs>(j => j.RunSynthesisAsync(sessionId, null));
```

4. In `RetrySynthesis`, replace:

```csharp
        var sessionId = p.SessionId;
        _ = Task.Run(() => RunSynthesisAsync(sessionId, _scopes, _hub));
        return Ok(new { retrying = true });
```

with:

```csharp
        var sessionId = p.SessionId;
        _jobs.Enqueue<BackgroundJobs>(j => j.RunSynthesisAsync(sessionId, null));
        return Ok(new { retrying = true });
```

(`null` for the `PerformContext?` parameter — Hangfire substitutes the real context at execution time; this is the documented pattern.)

5. Delete the entire private static method `RunSynthesisAsync` (lines ~127-216) — its logic now lives in `BackgroundJobs.RunSynthesisAsync`. Keep the `CoachMessageRequest`/`ReadyRequest` records at the bottom of the file.

- [ ] **Step 2: Build and test**

Run: `dotnet build mediator-api/src/Mediator.Api/Mediator.Api.csproj && dotnet test mediator-api`
Expected: build OK (no unused-using warnings for `System.Text.Json` if it's still used by `SendMessage`/`GetDialog` — it is), all tests pass.

- [ ] **Step 3: Commit**

```bash
git add mediator-api/src/Mediator.Api/Controllers/CoachingController.cs
git commit -m "feat(api): synthesis runs as Hangfire job — survives redeploys, 1 auto-retry"
```

---

### Task 5: WikiController rebuild returns 202 and enqueues

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Controllers/WikiController.cs`

- [ ] **Step 1: Rewire the controller**

1. Add `using Hangfire;` to the usings.
2. Constructor: drop `IAiGatewayService _ai` and `IEncryptionService _enc` (only `Rebuild` used them; the logic moved to `BackgroundJobs`), add `IBackgroundJobClient _jobs`:

```csharp
    private readonly IRelationshipService _relationships;
    private readonly AppDbContext _db;
    private readonly IBackgroundJobClient _jobs;
    private readonly string _wikiBasePath;
    private readonly ILogger<WikiController> _log;

    public WikiController(IRelationshipService relationships, AppDbContext db,
        IBackgroundJobClient jobs, IConfiguration config, ILogger<WikiController> log)
    {
        _relationships = relationships;
        _db = db;
        _jobs = jobs;
        _wikiBasePath = config["WikiBasePath"] ?? "/data/wikis";
        _log = log;
    }
```

3. Replace the entire `Rebuild` method body with:

```csharp
    // POST /api/wiki/rebuild — re-generates wiki from all completed sessions in
    // the DB. The replay runs as a Hangfire job (it takes minutes of LLM calls —
    // far past any proxy timeout); this endpoint only counts and enqueues.
    [HttpPost("rebuild")]
    public async Task<IActionResult> Rebuild()
    {
        var total = await _db.Sessions.CountAsync(s =>
            s.RelationshipId != null &&
            s.Participants.Any(p => p.UserId == UserId) &&
            (s.Status == SessionStatus.ReportsReady ||
             s.Status == SessionStatus.JointSession ||
             s.Status == SessionStatus.Agreed));

        if (total == 0)
            return Ok(new { started = false, total = 0, message = "No completed sessions found." });

        _jobs.Enqueue<BackgroundJobs>(j => j.RebuildWikiAsync(UserId));
        _log.LogInformation("wiki rebuild: enqueued for user {UserId} ({Total} candidate sessions)", UserId, total);
        return Accepted(new { started = true, total });
    }
```

4. Remove now-unused usings if the compiler flags them (`Mediator.Api.Models` is still needed for `SessionStatus`; `Microsoft.EntityFrameworkCore` is still needed for `CountAsync`).

- [ ] **Step 2: Build and test**

Run: `dotnet build mediator-api/src/Mediator.Api/Mediator.Api.csproj && dotnet test mediator-api`
Expected: build OK, all tests pass.

- [ ] **Step 3: Commit**

```bash
git add mediator-api/src/Mediator.Api/Controllers/WikiController.cs
git commit -m "feat(api): wiki rebuild enqueues Hangfire job, returns 202 immediately"
```

---

### Task 6: Frontend — rebuild is now asynchronous

**Files:**
- Modify: `mediator-web/src/api/client.ts:136`
- Modify: `mediator-web/src/pages/ProfilePage.tsx` (handleRebuild, ~line 35)
- Modify: `mediator-web/src/pages/ProjectPage.tsx` (handleRebuild, ~line 58)

- [ ] **Step 1: Update the response type in client.ts**

Replace:

```ts
  rebuildWiki: () => req<{ rebuilt: number; total?: number; message?: string }>('/api/wiki/rebuild', { method: 'POST' }),
```

with:

```ts
  rebuildWiki: () => req<{ started: boolean; total: number; message?: string }>('/api/wiki/rebuild', { method: 'POST' }),
```

- [ ] **Step 2: Update both handleRebuild handlers**

In **both** `ProfilePage.tsx` and `ProjectPage.tsx`, replace the message logic inside `handleRebuild`:

```ts
      const data = await api.rebuildWiki()
      setWikiMsg(data.rebuilt === 0
        ? 'Нет завершённых сессий для восстановления'
        : `Вики восстановлена (${data.rebuilt} сессий)`)
```

with:

```ts
      const data = await api.rebuildWiki()
      setWikiMsg(!data.started
        ? 'Нет завершённых сессий для восстановления'
        : `Перестройка запущена (${data.total} сессий) — займёт несколько минут. Вики обновится автоматически.`)
```

Leave the surrounding `try/catch/finally` (error message, `setRebuilding`) untouched.

- [ ] **Step 3: Build**

Run: `cd mediator-web && npm run build`
Expected: tsc + vite build succeed. (No `rebuilt` references may remain — `tsc` will catch any.)

- [ ] **Step 4: Commit (from repo root)**

```bash
git add mediator-web/src/api/client.ts mediator-web/src/pages/ProfilePage.tsx mediator-web/src/pages/ProjectPage.tsx
git commit -m "feat(web): rebuild wiki is async — show 'started' message instead of waiting"
```

---

### Task 7: Full verification

- [ ] **Step 1: Run every suite**

```bash
dotnet test mediator-api
cd mediator-web && npm run build && cd ..
cd mediator-ai && python -m pytest && cd ..
```

Expected: .NET all green (37 existing + 5 new), web build clean, Python suite untouched and green (84).

- [ ] **Step 2: Grep for leftovers**

```bash
grep -rn "Task.Run" mediator-api/src --include="*.cs"
grep -rn "IServiceScopeFactory" mediator-api/src/Mediator.Api/Controllers --include="*.cs"
grep -rn "data.rebuilt" mediator-web/src
```

Expected: no `Task.Run` for synthesis in controllers, no `IServiceScopeFactory` in controllers, no `data.rebuilt` in web.

- [ ] **Step 3: Commit anything outstanding, then finishing-a-development-branch**

Use superpowers:finishing-a-development-branch (tests → options → PR).

**Manual verification after deploy (user-side, not in this plan):**
1. Coolify Redeploy from merged main.
2. Profile page → «Пересоздать вики из базы» → instant message «Перестройка запущена…» (no 504).
3. Wait a few minutes → «Скачать вики» → `my-wiki.zip` contains regenerated files.
4. Check API logs for `wiki rebuild: done — N/N sessions replayed`.
