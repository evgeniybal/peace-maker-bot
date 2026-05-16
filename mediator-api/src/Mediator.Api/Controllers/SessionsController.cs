using System.ComponentModel.DataAnnotations;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/sessions")]
public class SessionsController : ControllerBase
{
    private readonly ISessionService _sessions;
    public SessionsController(ISessionService sessions) => _sessions = sessions;

    [HttpPost]
    public async Task<IActionResult> Create()
    {
        var session = await _sessions.CreateSessionAsync();
        var tokens = session.Participants.Select(p => p.Token).OrderBy(t => t).ToList();
        if (tokens.Count != 2)
            return StatusCode(500, "Session creation failed: unexpected participant count.");
        return Ok(new { sessionId = session.Id, tokenA = tokens[0], tokenB = tokens[1] });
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
