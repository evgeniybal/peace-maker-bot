using System.IO.Compression;
using System.Security.Claims;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/wiki"), Authorize]
public class WikiController : ControllerBase
{
    private readonly IRelationshipService _relationships;
    private readonly string _wikiBasePath;

    public WikiController(IRelationshipService relationships, IConfiguration config)
    {
        _relationships = relationships;
        _wikiBasePath = config["WikiBasePath"] ?? "/data/wikis";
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

    private FileResult ZipDirectory(string sourceDir, string zipName)
    {
        var ms = new MemoryStream();
        ZipFile.CreateFromDirectory(sourceDir, ms,
            CompressionLevel.Fastest, includeBaseDirectory: false);
        ms.Position = 0;
        return File(ms, "application/zip", zipName);
    }
}
