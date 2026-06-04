using System.IO.Compression;
using System.Security.Claims;
using System.Text.Json;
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
    private readonly IAiGatewayService _ai;
    private readonly IEncryptionService _enc;
    private readonly AppDbContext _db;
    private readonly string _wikiBasePath;
    private readonly ILogger<WikiController> _log;

    public WikiController(IRelationshipService relationships, IAiGatewayService ai,
        IEncryptionService enc, AppDbContext db, IConfiguration config, ILogger<WikiController> log)
    {
        _relationships = relationships;
        _ai = ai;
        _enc = enc;
        _db = db;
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

    // POST /api/wiki/rebuild — re-generates wiki from all completed sessions in the DB.
    // Idempotent: safe to call multiple times.
    [HttpPost("rebuild")]
    public async Task<IActionResult> Rebuild()
    {
        // Search by participant userId directly — works even if relationship is archived.
        var sessions = await _db.Sessions
            .Include(s => s.Participants).ThenInclude(p => p.User)
            .Include(s => s.SharedOutput)
            .Where(s => s.RelationshipId != null &&
                        s.Participants.Any(p => p.UserId == UserId) &&
                        (s.Status == SessionStatus.ReportsReady ||
                         s.Status == SessionStatus.JointSession ||
                         s.Status == SessionStatus.Agreed))
            .OrderBy(s => s.RoundNumber)
            .ToListAsync();

        if (sessions.Count == 0)
            return Ok(new { rebuilt = 0, message = "No completed sessions found." });

        // Wipe before replay so stale nodes from the old pipeline don't survive.
        // Only after confirming there are sessions to replay. The replay rewrites
        // BOTH participants' nodes, so wipe every participant's user dir — not just
        // the caller's — or the partner's wiki accumulates stale duplicates.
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

        return Ok(new { rebuilt, total = sessions.Count });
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
