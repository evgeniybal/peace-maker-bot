using System.Security.Claims;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/relationships"), Authorize]
public class RelationshipsController : ControllerBase
{
    private readonly IRelationshipService _relationships;
    public RelationshipsController(IRelationshipService relationships) =>
        _relationships = relationships;

    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue("sub")!);

    [HttpPost]
    public async Task<IActionResult> Create()
    {
        try
        {
            var rel = await _relationships.CreateInviteAsync(UserId);
            return Ok(new
            {
                relationshipId = rel.Id,
                inviteToken = rel.InviteToken,
                status = rel.Status.ToString(),
                inviteExpiresAt = rel.InviteExpiresAt,
            });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }

    [HttpPost("accept/{inviteToken}")]
    public async Task<IActionResult> Accept(Guid inviteToken)
    {
        var rel = await _relationships.AcceptInviteAsync(inviteToken, UserId);
        if (rel is null) return BadRequest(new { error = "Invite not found, expired, or invalid." });
        return Ok(new { relationshipId = rel.Id, status = rel.Status.ToString() });
    }

    [HttpPost("archive")]
    public async Task<IActionResult> Archive()
    {
        await _relationships.ArchiveAsync(UserId);
        return NoContent();
    }

    [HttpGet("active")]
    public async Task<IActionResult> GetActive()
    {
        var rel = await _relationships.GetActiveAsync(UserId);
        if (rel is null) return NotFound();
        return Ok(new
        {
            relationshipId = rel.Id,
            status = rel.Status.ToString(),
            roundCount = rel.Sessions.Count(s => s.Status.ToString() != "Failed"),
            inviteToken = rel.Status == RelationshipStatus.Pending ? rel.InviteToken : (Guid?)null,
        });
    }
}
