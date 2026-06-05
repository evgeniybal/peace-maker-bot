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
    private readonly IRoundService _rounds;
    private readonly IAiGatewayService _ai;
    private readonly IEncryptionService _enc;
    private readonly AppDbContext _db;
    private readonly IHubContext<SessionHub> _hub;
    private readonly IBackgroundJobClient _jobs;
    private readonly string _wikiBasePath;
    private readonly ILogger<BackgroundJobs> _log;

    public BackgroundJobs(IRoundService rounds, IAiGatewayService ai,
        IEncryptionService enc, AppDbContext db, IHubContext<SessionHub> hub,
        IBackgroundJobClient jobs, IConfiguration config, ILogger<BackgroundJobs> log)
    {
        _rounds = rounds; _ai = ai; _enc = enc; _db = db; _hub = hub; _jobs = jobs;
        _wikiBasePath = config["WikiBasePath"] ?? "/data/wikis";
        _log = log;
    }

    // One automatic retry: LLM calls are expensive, one re-run covers transient
    // failures. SynthesisFailed is only sent on the FINAL attempt so the
    // frontend keeps its spinner while a retry is pending.
    [AutomaticRetry(Attempts = 1)]
    public async Task RunSynthesisAsync(Guid roundId, PerformContext? context)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            _log.LogInformation("synthesis START for round {RoundId}", roundId);
            var round = await _rounds.GetRoundWithParticipantsAsync(roundId);
            // Sort by Token for deterministic A/B assignment regardless of EF load order
            var parts = round.Participants.OrderBy(p => p.Token).ToList();

            if (parts[0].CoachingDialogEncrypted is null || parts[1].CoachingDialogEncrypted is null)
            {
                // Data won't appear by itself — notify and return WITHOUT throwing
                // (no point retrying).
                _log.LogError("synthesis ABORTED for round {RoundId}: missing dialog data", roundId);
                foreach (var participant in round.Participants)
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

            _log.LogInformation("synthesis calling AI for round {RoundId} (A={A} msgs, B={B} msgs)",
                roundId, dialogA.Count, dialogB.Count);
            var result = await _ai.SynthesizeAsync(dialogA, dialogB, nameA, nameB);

            if (string.IsNullOrEmpty(result.ReportA) || string.IsNullOrEmpty(result.ReportB) || string.IsNullOrEmpty(result.SharedReport))
                throw new InvalidOperationException("Synthesis returned empty reports");

            await _rounds.SaveReportsAsync(roundId,
                tokenA, _enc.Encrypt(result.ReportA),
                tokenB, _enc.Encrypt(result.ReportB),
                _enc.Encrypt(result.SharedReport),
                result.CommonThemesJson);

            // Wiki update is a SEPARATE job: a failed wiki linker must not re-run
            // the expensive synthesis. The job re-reads the just-saved reports.
            if (round.SessionId.HasValue &&
                parts[0].UserId.HasValue && parts[1].UserId.HasValue)
            {
                // Best-effort follow-on: an enqueue failure must not abort the
                // success path — reports are already saved at this point.
                try { _jobs.Enqueue<BackgroundJobs>(j => j.UpdateSessionWikiAsync(roundId)); }
                catch (Exception enqueueEx)
                {
                    _log.LogWarning(enqueueEx, "wiki-update enqueue failed for round {RoundId}", roundId);
                }
            }

            _log.LogInformation("synthesis DONE for round {RoundId} in {Sec:0.0}s — reports saved",
                roundId, sw.Elapsed.TotalSeconds);
            foreach (var participant in round.Participants)
                await _hub.Clients.Group(participant.Token.ToString()).SendAsync("ReportsReady");
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "synthesis FAILED for round {RoundId} after {Sec:0.0}s",
                roundId, sw.Elapsed.TotalSeconds);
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
                    await _rounds.MarkFailedAsync(roundId);
                    var errRound = await _rounds.GetRoundWithParticipantsAsync(roundId);
                    foreach (var participant in errRound.Participants)
                        await _hub.Clients.Group(participant.Token.ToString()).SendAsync("SynthesisFailed");
                }
                catch (Exception notifyEx)
                {
                    _log.LogError(notifyEx, "synthesis failure-notification error for round {RoundId}", roundId);
                }
            }
            throw; // let Hangfire record the failure and schedule the retry
        }
    }

    // Best-effort, no user-facing notification (same as the old fire-and-forget).
    // Failures land in logs and Hangfire's failed set.
    [AutomaticRetry(Attempts = 2)]
    public async Task UpdateSessionWikiAsync(Guid roundId)
    {
        var round = await _db.Rounds
            .Include(r => r.Session).ThenInclude(s => s!.Contact)
            .Include(r => r.Participants)
            .Include(r => r.SharedOutput)
            .FirstOrDefaultAsync(r => r.Id == roundId);
        if (round is null)
        {
            _log.LogWarning("wiki update: round {RoundId} not found", roundId);
            return;
        }

        var parts = round.Participants.OrderBy(p => p.Token).ToList();
        if (round.Session is null || parts.Count < 2 ||
            !parts[0].UserId.HasValue || !parts[1].UserId.HasValue ||
            round.SharedOutput is null ||
            parts[0].PersonalReportEncrypted is null || parts[1].PersonalReportEncrypted is null)
        {
            _log.LogInformation("wiki update: round {RoundId} not eligible (anonymous or incomplete) — skipping", roundId);
            return;
        }

        var reportA = _enc.Decrypt(parts[0].PersonalReportEncrypted!);
        var reportB = _enc.Decrypt(parts[1].PersonalReportEncrypted!);
        var shared = _enc.Decrypt(round.SharedOutput.SharedReportEncrypted);

        await _ai.UpdateSessionWikiAsync(
            round.Session.ContactId, round.Session.TopicSlug, round.Session.Topic,
            round.RoundNumber,
            new[]
            {
                (parts[0].UserId!.Value, parts[0].DisplayName, reportA),
                (parts[1].UserId!.Value, parts[1].DisplayName, reportB),
            },
            shared, parts[0].DisplayName, parts[1].DisplayName);
        _log.LogInformation("wiki update: round {RoundId} round {Round} OK", roundId, round.RoundNumber);
    }

    // No auto-retry: wipe+replay is idempotent and the user re-triggers it with
    // the button. DisableConcurrentExecution serializes overlapping rebuilds.
    // The lock is deliberately GLOBAL (method-level), not per-user: partners in
    // one contact have different userIds but wipe the same shared project
    // dir, so a per-user lock would not serialize the case that matters.
    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public async Task RebuildWikiAsync(Guid userId, PerformContext? context)
    {
        // Search by participant userId directly — works even if contact is from any era.
        var rounds = await _db.Rounds
            .Include(r => r.Session).ThenInclude(s => s!.Contact)
            .Include(r => r.Participants).ThenInclude(p => p.User)
            .Include(r => r.SharedOutput)
            .Where(r => r.SessionId != null &&
                        r.Participants.Any(p => p.UserId == userId) &&
                        (r.Status == RoundStatus.ReportsReady ||
                         r.Status == RoundStatus.JointSession ||
                         r.Status == RoundStatus.Agreed))
            .OrderBy(r => r.Session!.CreatedAt).ThenBy(r => r.RoundNumber)
            .ToListAsync();

        if (rounds.Count == 0)
        {
            _log.LogInformation("wiki rebuild: no completed rounds for user {UserId}", userId);
            return;
        }

        // Wipe before replay so stale nodes from the old pipeline don't survive.
        // The replay rewrites BOTH participants' nodes, so wipe every
        // participant's user dir — not just the caller's — or the partner's
        // wiki accumulates stale duplicates.
        var userIds = rounds
            .SelectMany(r => r.Participants)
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
        var contactIds = rounds.Select(r => r.Session!.ContactId).Distinct().ToList();
        foreach (var contactId in contactIds)
        {
            var projDir = Path.Combine(_wikiBasePath, "projects", contactId.ToString());
            if (Directory.Exists(projDir))
                Directory.Delete(projDir, recursive: true);
        }
        _log.LogInformation("wiki rebuild: wiped {UserCount} user dir(s) and {ProjectCount} project dir(s)",
            userIds.Count, contactIds.Count);

        // Progress is exposed through Hangfire job parameters so /api/wiki/status
        // can show "round N of M" — it survives page reloads and redeploys.
        context?.SetJobParameter("ProgressTotal", rounds.Count);
        context?.SetJobParameter("ProgressDone", 0);

        int rebuilt = 0;
        for (var i = 0; i < rounds.Count; i++)
        {
            // "i rounds fully processed" — written at iteration start so the
            // early continues below can't leave the counter stale.
            context?.SetJobParameter("ProgressDone", i);
            var round = rounds[i];
            var parts = round.Participants.OrderBy(p => p.Token).ToList();
            if (parts.Count < 2) continue;

            var sharedOutput = round.SharedOutput;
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
                    round.Session!.ContactId,
                    round.Session.TopicSlug,
                    round.Session.Topic,
                    round.RoundNumber,
                    new[]
                    {
                        (parts[0].UserId ?? Guid.Empty, nameA, reportA),
                        (parts[1].UserId ?? Guid.Empty, nameB, reportB),
                    },
                    sharedReport,
                    nameA,
                    nameB);

                rebuilt++;
                _log.LogInformation("wiki rebuild: round {RoundId} round {Round} OK", round.Id, round.RoundNumber);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "wiki rebuild: round {RoundId} round {Round} FAILED", round.Id, round.RoundNumber);
            }
        }
        context?.SetJobParameter("ProgressDone", rounds.Count);

        _log.LogInformation("wiki rebuild: done — {Rebuilt}/{Total} rounds replayed", rebuilt, rounds.Count);
    }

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
}
