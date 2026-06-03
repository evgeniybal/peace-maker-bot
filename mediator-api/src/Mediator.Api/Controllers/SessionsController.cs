using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/sessions")]
public class SessionsController : ControllerBase
{
    private readonly ISessionService _sessions;
    private readonly IRelationshipService _relationships;

    public SessionsController(ISessionService sessions, IRelationshipService relationships)
    {
        _sessions = sessions; _relationships = relationships;
    }

    [HttpPost("anonymous")]
    public async Task<IActionResult> Create()
    {
        var session = await _sessions.CreateSessionAsync();
        var tokens = session.Participants.Select(p => p.Token).OrderBy(t => t).ToList();
        if (tokens.Count != 2)
            return StatusCode(500, "Session creation failed: unexpected participant count.");
        return Ok(new { sessionId = session.Id, tokenA = tokens[0], tokenB = tokens[1] });
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> CreateAuthenticated()
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub")!);
        var rel = await _relationships.GetActiveAsync(userId);
        if (rel is null) return BadRequest(new { error = "No active relationship found." });
        if (rel.PartnerId is null) return BadRequest(new { error = "Partner has not accepted the invite yet." });
        var roundNumber = rel.Sessions.Count(s => s.Status.ToString() != "Failed") + 1;
        var userBId = rel.InitiatorId == userId ? rel.PartnerId.Value : rel.InitiatorId;
        var session = await _sessions.CreateSessionForRelationshipAsync(
            rel.Id, userId, userBId, roundNumber);
        var tokens = session.Participants.Select(p => p.Token).OrderBy(t => t).ToList();
        return Ok(new
        {
            sessionId = session.Id,
            tokenA = tokens[0],
            tokenB = tokens[1],
            roundNumber = session.RoundNumber,
        });
    }

    [HttpGet("{token}")]
    public async Task<IActionResult> Get(Guid token)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();
        return Ok(new {
            sessionId = p.SessionId,
            token = p.Token,
            displayName = p.DisplayName,
            sessionStatus = p.Session.Status.ToString(),
            isReady = p.IsReady
        });
    }

    [HttpPut("{token}/name")]
    public async Task<IActionResult> SetName(Guid token, [FromBody] SetNameRequest req)
    {
        var found = await _sessions.SetDisplayNameAsync(token, req.DisplayName);
        return found ? NoContent() : NotFound();
    }
}

public record SetNameRequest([Required, MaxLength(100)] string DisplayName);
