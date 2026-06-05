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
    private readonly AppDbContext _db;
    private readonly IBackgroundJobClient _jobs;
    private readonly string _wikiBasePath;
    private readonly ILogger<WikiController> _log;

    public WikiController(AppDbContext db,
        IBackgroundJobClient jobs, IConfiguration config, ILogger<WikiController> log)
    {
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

    [HttpGet("profile/graph")]
    public IActionResult ProfileGraph()
    {
        var userDir = Path.Combine(_wikiBasePath, "users", UserId.ToString());
        if (!Directory.Exists(userDir))
            return NotFound(new { error = "No wiki found for this user yet." });
        return Ok(WikiGraphBuilder.Build(userDir, null));
    }

    // POST /api/wiki/rebuild — re-generates wiki from all completed rounds in
    // the DB. The replay runs as a Hangfire job (it takes minutes of LLM calls —
    // far past any proxy timeout); this endpoint only counts and enqueues.
    [HttpPost("rebuild")]
    public async Task<IActionResult> Rebuild()
    {
        // Don't pile up duplicate jobs: clicks from two browsers (or partners)
        // would queue behind the global lock and replay the same data again.
        if (GetRebuildState().Active)
            return Accepted(new { started = true, alreadyRunning = true, total = 0 });

        var total = await _db.Rounds.CountAsync(r =>
            r.SessionId != null &&
            r.Participants.Any(p => p.UserId == UserId) &&
            (r.Status == RoundStatus.ReportsReady ||
             r.Status == RoundStatus.JointSession ||
             r.Status == RoundStatus.Agreed));

        if (total == 0)
            return Ok(new { started = false, total = 0, message = "No completed rounds found." });

        _jobs.Enqueue<BackgroundJobs>(j => j.RebuildWikiAsync(UserId, null));
        _log.LogInformation("wiki rebuild: enqueued for user {UserId} ({Total} candidate rounds)", UserId, total);
        return Accepted(new { started = true, total });
    }

    [HttpGet("/api/contacts/{contactId}/wiki/status")]
    public async Task<IActionResult> Status(Guid contactId)
    {
        if (!await IsMemberAsync(contactId)) return NotFound();
        var (rebuilding, done, total) = GetRebuildState();
        var personaDir = Path.Combine(_wikiBasePath, "users", UserId.ToString());
        var projectDir = Path.Combine(_wikiBasePath, "projects", contactId.ToString());
        var hasWiki = !rebuilding &&
            (Directory.Exists(personaDir) || Directory.Exists(projectDir));
        return Ok(new { rebuilding, progressDone = done, progressTotal = total, hasWiki });
    }

    [HttpGet("/api/contacts/{contactId}/wiki/download")]
    public async Task<IActionResult> DownloadUnifiedVault(Guid contactId)
    {
        if (!await IsMemberAsync(contactId)) return NotFound();
        if (GetRebuildState().Active)
            return Conflict(new { error = "rebuild_in_progress" });

        var personaDir = Path.Combine(_wikiBasePath, "users", UserId.ToString());
        var hasPersona = Directory.Exists(personaDir);
        var projectDir = Path.Combine(_wikiBasePath, "projects", contactId.ToString());
        var hasProject = Directory.Exists(projectDir);

        if (!hasPersona && !hasProject)
            return NotFound(new { error = "No wiki yet — complete a round first." });

        var ms = WikiVaultBuilder.Build(hasPersona ? personaDir : null,
                                        hasProject ? projectDir : null);
        return File(ms, "application/zip", "my-wiki.zip");
    }

    [HttpGet("/api/contacts/{contactId}/wiki/graph")]
    public async Task<IActionResult> ContactGraph(Guid contactId)
    {
        if (!await IsMemberAsync(contactId)) return NotFound();
        if (GetRebuildState().Active)
            return Conflict(new { error = "rebuild_in_progress" });

        var personaDir = Path.Combine(_wikiBasePath, "users", UserId.ToString());
        var hasPersona = Directory.Exists(personaDir);
        var projectDir = Path.Combine(_wikiBasePath, "projects", contactId.ToString());
        var hasProject = Directory.Exists(projectDir);

        if (!hasPersona && !hasProject)
            return NotFound(new { error = "No wiki yet — complete a round first." });

        return Ok(WikiGraphBuilder.Build(hasPersona ? personaDir : null,
                                         hasProject ? projectDir : null));
    }

    private Task<bool> IsMemberAsync(Guid contactId) =>
        _db.Contacts.AnyAsync(c => c.Id == contactId &&
            (c.UserAId == UserId || c.UserBId == UserId));

    // Any in-flight rebuild counts, not only this user's: a partner's rebuild wipes
    // and rewrites BOTH participants' dirs, and the global DisableConcurrentExecution
    // lock serializes rebuilds anyway. At this scale "someone is rebuilding" is the
    // honest signal that the vault is in flux. Progress comes from job parameters
    // that RebuildWikiAsync writes as it replays rounds.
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
