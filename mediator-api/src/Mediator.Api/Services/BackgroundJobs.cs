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
                // Best-effort follow-on: an enqueue failure must not abort the
                // success path — reports are already saved at this point.
                try { _jobs.Enqueue<BackgroundJobs>(j => j.UpdateSessionWikiAsync(sessionId)); }
                catch (Exception enqueueEx)
                {
                    _log.LogWarning(enqueueEx, "wiki-update enqueue failed for session {SessionId}", sessionId);
                }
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
                    // SaveReportsAsync may have left dirty entities in the shared
                    // scoped DbContext — clear them so the re-query below can't
                    // merge with (or flush) tainted state.
                    _db.ChangeTracker.Clear();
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
    // The lock is deliberately GLOBAL (method-level), not per-user: partners in
    // one relationship have different userIds but wipe the same shared project
    // dir, so a per-user lock would not serialize the case that matters.
    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public async Task RebuildWikiAsync(Guid userId, PerformContext? context)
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

        // Progress is exposed through Hangfire job parameters so /api/wiki/status
        // can show "session N of M" — it survives page reloads and redeploys.
        context?.SetJobParameter("ProgressTotal", sessions.Count);
        context?.SetJobParameter("ProgressDone", 0);

        int rebuilt = 0;
        for (var i = 0; i < sessions.Count; i++)
        {
            // "i sessions fully processed" — written at iteration start so the
            // early continues below can't leave the counter stale.
            context?.SetJobParameter("ProgressDone", i);
            var session = sessions[i];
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
        context?.SetJobParameter("ProgressDone", sessions.Count);

        _log.LogInformation("wiki rebuild: done — {Rebuilt}/{Total} sessions replayed", rebuilt, sessions.Count);
    }
}
