using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/sessions")]
public class SessionsController : ControllerBase
{
    private readonly ISessionService _sessions;
    private readonly IRelationshipService _relationships;
    private readonly AppDbContext _db;

    public SessionsController(ISessionService sessions, IRelationshipService relationships, AppDbContext db)
    {
        _sessions = sessions; _relationships = relationships; _db = db;
    }

    // GET /api/sessions — all sessions where the current user is a participant
    [HttpGet, Authorize]
    public async Task<IActionResult> List()
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub")!);
        var sessions = await _db.Participants
            .Where(p => p.UserId == userId && p.Session.RelationshipId != null)
            .Select(p => new
            {
                sessionId = p.SessionId,
                roundNumber = p.Session.RoundNumber,
                status = p.Session.Status.ToString(),
                createdAt = p.Session.CreatedAt,
            })
            .OrderByDescending(s => s.roundNumber)
            .ToListAsync();
        return Ok(sessions);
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
        // Return existing active session instead of creating a duplicate
        var existing = rel.Sessions.FirstOrDefault(s =>
            s.Status == SessionStatus.Waiting || s.Status == SessionStatus.Synthesizing);
        if (existing != null)
        {
            var myToken = existing.Participants.FirstOrDefault(p => p.UserId == userId)?.Token;
            if (myToken == null) return BadRequest(new { error = "Session participant not found." });
            return Ok(new
            {
                sessionId = existing.Id,
                tokenA = myToken,
                tokenB = myToken,
                roundNumber = existing.RoundNumber,
            });
        }

        var roundNumber = rel.Sessions.Count(s =>
            s.Status == SessionStatus.ReportsReady ||
            s.Status == SessionStatus.JointSession ||
            s.Status == SessionStatus.Agreed) + 1;
        var userBId = rel.InitiatorId == userId ? rel.PartnerId.Value : rel.InitiatorId;
        var session = await _sessions.CreateSessionForRelationshipAsync(
            rel.Id, userId, userBId, roundNumber);

        // Pre-populate display names from profiles
        var userA = await _db.Users.FindAsync(userId);
        var userB = await _db.Users.FindAsync(userBId);
        foreach (var p in session.Participants)
        {
            var name = p.UserId == userId ? userA?.Name : userB?.Name;
            if (!string.IsNullOrWhiteSpace(name))
                await _sessions.SetDisplayNameAsync(p.Token, name);
        }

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
