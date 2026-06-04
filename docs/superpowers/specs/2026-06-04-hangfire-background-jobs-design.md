# Hangfire Background Jobs — Design

**Date:** 2026-06-04
**Status:** Approved by user (вариант A из брейншторма)

## Problem

Three reliability gaps in mediator-api's long-running work:

1. **Synthesis dies on redeploy.** `CoachingController` runs synthesis via `_ = Task.Run(...)` (in-process, fire-and-forget). It survives the user closing the browser tab, but NOT an API container restart — Coolify Redeploy mid-synthesis leaves the session stuck in "synthesis running" with only the manual retry button as recovery.
2. **Wiki rebuild times out at nginx.** `POST /api/wiki/rebuild` replays every completed session through the two-pass LLM wiki pipeline *synchronously inside the HTTP request*. nginx's default `proxy_read_timeout` (60s) on the `/api/` location kills it: `upstream timed out ... POST /api/wiki/rebuild` (observed in production 2026-06-04). Kestrel finishes the work, but the user sees a 504.
3. **No retries, no serialization.** A transient LLM failure fails the whole synthesis permanently; nothing prevents heavy jobs from piling up concurrently.

## Decision

Use **Hangfire** with **PostgreSQL storage** (the existing database). Jobs are persisted, survive redeploys (interrupted jobs are re-queued when the server restarts), get automatic retries, and the enqueue API replaces both `Task.Run` and the synchronous rebuild.

Rejected alternatives:
- *Hand-rolled jobs table + BackgroundService* — reimplements Hangfire (~200 lines of retry/locking code to test ourselves).
- *In-process Channel + BackgroundService* — doesn't survive redeploy, which is the main gap.

## Architecture

### Packages (mediator-api/src/Mediator.Api/Mediator.Api.csproj)

- `Hangfire.AspNetCore` (1.8.*)
- `Hangfire.PostgreSql` (1.20.*) — community storage provider

### Wiring (Program.cs)

```csharp
builder.Services.AddHangfire(cfg => cfg
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(o => o.UseNpgsqlConnection(
        builder.Configuration.GetConnectionString("DefaultConnection"))));
builder.Services.AddHangfireServer(o => o.WorkerCount = 2);
```

- Hangfire creates its own `hangfire` schema in Postgres on first start — no EF migration needed.
- `WorkerCount = 2`: a long rebuild must not block a live couple's synthesis. Accepted minor risk: a rebuild and a session wiki-update could run concurrently and race on wiki files; rare (rebuild is a manual admin action), not guarded in v1.
- Dashboard: `app.UseHangfireDashboard("/hangfire")` **only when `app.Environment.IsDevelopment()`**. Production diagnostics = logs. (Exposing the dashboard in prod would need its own authorization filter — YAGNI.)

### Job class: `Services/BackgroundJobs.cs`

One class, instance methods, constructor-injected scoped dependencies (Hangfire creates a DI scope per job execution):

```csharp
public class BackgroundJobs
{
    public BackgroundJobs(ISessionService sessions, IAiGatewayService ai,
        IEncryptionService enc, AppDbContext db, IHubContext<SessionHub> hub,
        IConfiguration config, ILogger<BackgroundJobs> log) { ... }

    [AutomaticRetry(Attempts = 1)]
    public Task RunSynthesisAsync(Guid sessionId, PerformContext context) { ... }

    [AutomaticRetry(Attempts = 2)]
    public Task UpdateSessionWikiAsync(Guid sessionId) { ... }

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public Task RebuildWikiAsync(Guid userId) { ... }
}
```

**Privacy rule: job arguments are IDs only.** Hangfire serializes arguments to Postgres in plaintext. Reports and dialogs are encrypted at rest in our own tables; jobs receive `sessionId`/`userId` and read + decrypt the data themselves. No report text, dialog text, or names in job payloads.

### Job 1 — Synthesis (`RunSynthesisAsync`)

Logic moves from `CoachingController.RunSynthesisAsync` (private static) into `BackgroundJobs` nearly verbatim, minus the manual `IServiceScopeFactory` scope (Hangfire provides the scope).

Retry semantics:
- `[AutomaticRetry(Attempts = 1)]` — one automatic re-run on exception (LLM calls are expensive; 1 retry covers transient failures without burning tokens on hopeless cases).
- On exception: log, then check whether this is the **final attempt** via the `RetryCount` job parameter from `PerformContext` (`context.GetJobParameter<int>("RetryCount") >= 1`). Only on the final attempt: `MarkFailedAsync` + SignalR `SynthesisFailed`. Always rethrow so Hangfire records the failure and schedules the retry.
- The existing manual retry button (`POST /api/coaching/{token}/retry-synthesis`) stays as the user-facing backstop; it enqueues the same job.

After `SaveReportsAsync` succeeds, the wiki update is enqueued as a **separate job** (see Job 2) instead of the current inline fire-and-forget. Rationale: a failed wiki linker must not re-run the expensive synthesis, and vice versa.

SignalR events (`SynthesisStarted`, `ReportsReady`, `SynthesisFailed`) are unchanged — `IHubContext<SessionHub>` is a singleton, injectable into the job class. The frontend notices nothing.

### Job 2 — Session wiki update (`UpdateSessionWikiAsync(Guid sessionId)`)

Replaces the inline `_ = ai.UpdateSessionWikiAsync(...)` continuation inside synthesis. The job:
1. Loads the session (participants + shared output) from the DB.
2. If `RelationshipId` or either participant's `UserId` is missing, or reports are absent — logs and returns (no-op, same guard as today).
3. Decrypts reports, calls `IAiGatewayService.UpdateSessionWikiAsync(...)` with the same arguments as today.

`[AutomaticRetry(Attempts = 2)]`, no user-facing notification on failure (best-effort, as now) — failures land in logs and the Hangfire failed-jobs table.

### Job 3 — Wiki rebuild (`RebuildWikiAsync(Guid userId)`)

Logic moves from `WikiController.Rebuild` (query → wipe all participants' user dirs + project dirs → replay sessions in round order). `userId` is the caller; the session query stays scoped to sessions where the caller participates (unchanged semantics).

- `[AutomaticRetry(Attempts = 0)]` — a failed rebuild is re-triggered manually by clicking the button again (the wipe-then-replay is idempotent; auto-retrying a multi-minute LLM replay on error is wasteful).
- `[DisableConcurrentExecution(600)]` — a second rebuild enqueued while one runs waits up to 10 minutes for the lock instead of interleaving wipes with replays.

### Controller changes

**CoachingController:**
- Constructor: drop `IServiceScopeFactory`, add `IBackgroundJobClient _jobs`.
- `MarkReady` (both ready) and `RetrySynthesis`: replace `_ = Task.Run(() => RunSynthesisAsync(...))` with `_jobs.Enqueue<BackgroundJobs>(j => j.RunSynthesisAsync(sessionId, null!))` (Hangfire substitutes the real `PerformContext` at execution; `null!` is the documented pattern).
- Delete the private static `RunSynthesisAsync`.

**WikiController:**
- Constructor: add `IBackgroundJobClient _jobs`.
- `Rebuild`: keep the cheap session-count query in the request (so "no sessions" still returns immediately), then:
  - `0` sessions → `200 { started = false, total = 0, message = "No completed sessions found." }`
  - else → `_jobs.Enqueue<BackgroundJobs>(j => j.RebuildWikiAsync(UserId))` → `202 Accepted { started = true, total }`.
- The wipe/replay code moves to `BackgroundJobs.RebuildWikiAsync`.

### Frontend changes (mediator-web)

- `api/client.ts`: `rebuildWiki` response type becomes `{ started: boolean; total: number; message?: string }`.
- `ProfilePage.tsx` + `ProjectPage.tsx` `handleRebuild`:
  - `started === false` → «Нет завершённых сессий для восстановления»
  - `started === true` → «Перестройка запущена (N сессий) — займёт несколько минут. Вики обновится автоматически.»
  - error → «Ошибка при восстановлении» (unchanged)

No nginx changes: every long-running path now returns within milliseconds.

## Error handling summary

| Failure | Behavior |
|---|---|
| API redeploy mid-job | Hangfire re-queues interrupted jobs on server start |
| LLM transient error in synthesis | 1 auto-retry; final failure → session `Failed` + `SynthesisFailed` event + manual retry button |
| LLM error in wiki update | 2 auto-retries; then logged, visible in Hangfire failed set; next session's update or manual rebuild self-heals |
| Rebuild failure | Logged; user re-clicks the button (idempotent wipe+replay) |
| Two rebuilds enqueued | `DisableConcurrentExecution` serializes them |
| Postgres briefly down | Hangfire server reconnects; enqueue from a controller throws → standard 500 |

## Testing

- **Unit (Moq, existing style):** controllers get `Mock<IBackgroundJobClient>`; assert `Create(...)` is called with the right job type on `Rebuild` / `MarkReady`-both-ready paths if controller tests are added; at minimum, existing service test suites stay green.
- **`BackgroundJobs.UpdateSessionWikiAsync` guard logic** (missing relationship/userId/reports → no-op, no AI call) is unit-testable with the in-memory patterns already used in `SessionServiceTests`.
- **Manual verification (dev):** run API locally → `/hangfire` dashboard shows the queue; complete a session → synthesis + wiki-update jobs appear and succeed; click rebuild → 202 immediately, job visible, wiki files regenerated.
- **Production verification:** Coolify redeploy → rebuild → response is instant; wiki appears minutes later; no nginx 504.

## Out of scope (YAGNI)

- Hangfire dashboard in production (needs auth filter)
- Job progress reporting to the frontend (polling/SignalR for rebuild progress)
- File-level locking between rebuild and session wiki updates
- Recurring/scheduled jobs
- Queue priorities or multiple named queues
