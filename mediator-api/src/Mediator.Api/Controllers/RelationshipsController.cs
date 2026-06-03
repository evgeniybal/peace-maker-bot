using System.Security.Claims;
using Mediator.Api.Models;
using Mediator.Api.Services;
using static Mediator.Api.Models.SessionStatus;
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
        try
        {
            var rel = await _relationships.AcceptInviteAsync(inviteToken, UserId);
            return Ok(new { relationshipId = rel!.Id, status = rel.Status.ToString() });
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message switch
            {
                "invite_expired"           => BadRequest(new { error = "invite_expired" }),
                "invite_self"              => BadRequest(new { error = "invite_self" }),
                "partner_has_relationship" => BadRequest(new { error = "partner_has_relationship" }),
                _                          => NotFound(new { error = "invite_not_found" }),
            };
        }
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
        var inProgress = rel.Sessions.FirstOrDefault(s =>
            s.Status == Waiting || s.Status == Synthesizing ||
            s.Status == ReportsReady || s.Status == JointSession);
        var myToken = inProgress?.Participants.FirstOrDefault(p => p.UserId == UserId)?.Token;

        return Ok(new
        {
            relationshipId = rel.Id,
            status = rel.Status.ToString(),
            roundCount = rel.Sessions.Count(s =>
                s.Status == ReportsReady || s.Status == JointSession || s.Status == Agreed),
            inviteToken = rel.Status == RelationshipStatus.Pending ? rel.InviteToken : (Guid?)null,
            activeSession = inProgress == null ? null : new
            {
                sessionStatus = inProgress.Status.ToString(),
                myToken = myToken,
                roundNumber = inProgress.RoundNumber,
            },
        });
    }
}
