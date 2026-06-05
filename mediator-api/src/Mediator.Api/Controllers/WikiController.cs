using System.IO.Compression;
using System.Security.Claims;
using Hangfire;
using Hangfire.Common;
using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/wiki"), Authorize]
public class WikiController : ControllerBase
{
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

    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue("sub")!);

    [HttpGet("profile/download")]
    public IActionResult DownloadProfileWiki()
    {
        var userDir = Path.Combine(_wikiBasePath, "users", UserId.ToString());
        if (!Directory.Exists(userDir))
            return NotFound(new { error = "No wiki found for this user yet." });
        return ZipDirectory(userDir, $"profile-wiki-{UserId}.zip");
    }

    // POST /api/wiki/rebuild — re-generates wiki from all completed sessions in
    // the DB. The replay runs as a Hangfire job (it takes minutes of LLM calls —
    // far past any proxy timeout); this endpoint only counts and enqueues.
    [HttpPost("rebuild")]
    public async Task<IActionResult> Rebuild()
    {
        // Don't pile up duplicate jobs: clicks from two browsers (or partners)
        // would queue behind the global lock and replay the same data again.
        if (GetRebuildState().Active)
            return Accepted(new { started = true, alreadyRunning = true, total = 0 });

        var total = await _db.Sessions.CountAsync(s =>
            s.RelationshipId != null &&
            s.Participants.Any(p => p.UserId == UserId) &&
            (s.Status == SessionStatus.ReportsReady ||
             s.Status == SessionStatus.JointSession ||
             s.Status == SessionStatus.Agreed));

        if (total == 0)
            return Ok(new { started = false, total = 0, message = "No completed sessions found." });

        _jobs.Enqueue<BackgroundJobs>(j => j.RebuildWikiAsync(UserId, null));
        _log.LogInformation("wiki rebuild: enqueued for user {UserId} ({Total} candidate sessions)", UserId, total);
        return Accepted(new { started = true, total });
    }

    [HttpGet("project/download")]
    public async Task<IActionResult> DownloadProjectWiki()
    {
        var projectDir = await ResolveSessionsDirAsync();
        if (projectDir is null)
            return NotFound(new { error = "No project wiki yet — complete a session first." });
        return ZipDirectory(projectDir, $"project-wiki-{Path.GetFileName(projectDir)}.zip");
    }

    // GET /api/wiki/status — is a rebuild in flight (with progress), and is
    // there anything to download?
    [HttpGet("status")]
    public async Task<IActionResult> Status()
    {
        var (rebuilding, done, total) = GetRebuildState();
        var personaDir = Path.Combine(_wikiBasePath, "users", UserId.ToString());
        var hasWiki = !rebuilding &&
            (Directory.Exists(personaDir) || await ResolveSessionsDirAsync() is not null);
        return Ok(new { rebuilding, progressDone = done, progressTotal = total, hasWiki });
    }

    // GET /api/wiki/download — unified vault: my persona + our shared sessions.
    [HttpGet("download")]
    public async Task<IActionResult> DownloadUnifiedVault()
    {
        // The rebuild wipes the wiki dirs first and replays for minutes — a download
        // mid-rebuild would zip a half-built (or empty) vault.
        if (GetRebuildState().Active)
            return Conflict(new { error = "rebuild_in_progress" });

        var personaDir = Path.Combine(_wikiBasePath, "users", UserId.ToString());
        var hasPersona = Directory.Exists(personaDir);
        var sessionsDir = await ResolveSessionsDirAsync();

        if (!hasPersona && sessionsDir is null)
            return NotFound(new { error = "No wiki yet — complete a session first." });

        var ms = WikiVaultBuilder.Build(hasPersona ? personaDir : null, sessionsDir);
        return File(ms, "application/zip", "my-wiki.zip");
    }

    // The relationship that owns the user's sessions may have been archived since
    // (re-created invite) — the active relationship would then point at a project
    // dir that doesn't exist while the real wiki sits under the old relationship id.
    // Resolve from the user's own sessions (newest first), like the rebuild does;
    // fall back to the active relationship.
    private async Task<string?> ResolveSessionsDirAsync()
    {
        var relIds = await _db.Sessions
            .Where(s => s.RelationshipId != null && s.Participants.Any(p => p.UserId == UserId))
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => s.RelationshipId!.Value)
            .ToListAsync();

        var rel = await _relationships.GetActiveAsync(UserId);
        if (rel is not null) relIds.Add(rel.Id);

        foreach (var relId in relIds.Distinct())
        {
            var dir = Path.Combine(_wikiBasePath, "projects", relId.ToString());
            if (Directory.Exists(dir)) return dir;
        }
        return null;
    }

    // Any in-flight rebuild counts, not only this user's: a partner's rebuild wipes
    // and rewrites BOTH participants' dirs, and the global DisableConcurrentExecution
    // lock serializes rebuilds anyway. At this scale "someone is rebuilding" is the
    // honest signal that the vault is in flux. Progress comes from job parameters
    // that RebuildWikiAsync writes as it replays sessions.
    private (bool Active, int? Done, int? Total) GetRebuildState()
    {
        try
        {
            var monitoring = JobStorage.Current.GetMonitoringApi();
            static bool IsRebuild(Job? job) =>
                job?.Type == typeof(BackgroundJobs) &&
                job.Method.Name == nameof(BackgroundJobs.RebuildWikiAsync);

            var processing = monitoring.ProcessingJobs(0, 100)
                .FirstOrDefault(j => IsRebuild(j.Value?.Job));
            if (processing.Key is not null)
            {
                using var conn = JobStorage.Current.GetConnection();
                int? Param(string name) =>
                    int.TryParse(conn.GetJobParameter(processing.Key, name), out var v) ? v : null;
                return (true, Param("ProgressDone"), Param("ProgressTotal"));
            }

            foreach (var queue in monitoring.Queues())
                if (monitoring.EnqueuedJobs(queue.Name, 0, 100).Any(j => IsRebuild(j.Value?.Job)))
                    return (true, null, null);
            return (false, null, null);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "wiki status: could not query Hangfire monitoring");
            return (false, null, null);
        }
    }

    private FileResult ZipDirectory(string sourceDir, string zipName)
    {
        var ms = new MemoryStream();
        ZipFile.CreateFromDirectory(sourceDir, ms,
            CompressionLevel.Fastest, includeBaseDirectory: false);
        ms.Position = 0;
        return File(ms, "application/zip", zipName);
    }
}
