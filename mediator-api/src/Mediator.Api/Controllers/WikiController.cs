using System.IO.Compression;
using System.Security.Claims;
using Hangfire;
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

    private FileResult ZipDirectory(string sourceDir, string zipName)
    {
        var ms = new MemoryStream();
        ZipFile.CreateFromDirectory(sourceDir, ms,
            CompressionLevel.Fastest, includeBaseDirectory: false);
        ms.Position = 0;
        return File(ms, "application/zip", zipName);
    }
}
