using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Hangfire;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Controllers;

[ApiController, Authorize]
public class SessionsController : ControllerBase
{
    private readonly ISessionService _sessions;
    private readonly IEncryptionService _enc;
    private readonly IBackgroundJobClient _jobs;
    public SessionsController(ISessionService sessions, IEncryptionService enc, IBackgroundJobClient jobs)
    {
        _sessions = sessions;
        _enc = enc;
        _jobs = jobs;
    }

    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue("sub")!);

    [HttpPost("api/contacts/{contactId}/sessions")]
    public async Task<IActionResult> Create(Guid contactId, [FromBody] CreateSessionRequest req)
    {
        try
        {
            var (session, round) = await _sessions.CreateSessionAsync(contactId, UserId, req.Topic);
            var myToken = round.Participants.First(p => p.UserId == UserId).Token;
            return Ok(new { sessionId = session.Id, roundId = round.Id, myToken });
        }
        catch (InvalidOperationException)
        {
            return NotFound(new { error = "contact_not_found" });
        }
    }

    [HttpPost("api/sessions/{id}/rounds")]
    public async Task<IActionResult> NextRound(Guid id)
    {
        try
        {
            var round = await _sessions.CreateNextRoundAsync(id, UserId);
            var myToken = round.Participants.First(p => p.UserId == UserId).Token;
            return Ok(new { roundId = round.Id, roundNumber = round.RoundNumber, myToken });
        }
        catch (DbUpdateException)
        {
            // Race: parallel requests both passed the in-memory check, but the
            // unique (SessionId, RoundNumber) DB index rejected the second insert.
            // Behave as if the loser saw the winner's in-progress round.
            return Conflict(new { error = "round_in_progress" });
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message switch
            {
                "round_in_progress" => Conflict(new { error = "round_in_progress" }),
                "session_resolved"  => Conflict(new { error = "session_resolved" }),
                _                   => NotFound(new { error = "session_not_found" }),
            };
        }
    }

    [HttpPost("api/sessions/{id}/resolve")]
    public async Task<IActionResult> Resolve(Guid id)
    {
        try
        {
            await _sessions.ResolveAsync(id, UserId);
            // Best-effort follow-on: the resolve itself already succeeded.
            try { _jobs.Enqueue<Services.BackgroundJobs>(j => j.GenerateSessionSummaryAsync(id)); }
            catch (Exception) { /* summary can be re-enqueued via Hangfire if ever needed */ }
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message == "round_in_progress"
                ? Conflict(new { error = "round_in_progress" })
                : NotFound(new { error = "session_not_found" });
        }
    }

    [HttpGet("api/sessions/{id}")]
    public async Task<IActionResult> Get(Guid id)
    {
        var session = await _sessions.GetSessionForUserAsync(id, UserId);
        if (session is null) return NotFound();
        return Ok(new
        {
            sessionId = session.Id,
            topic = session.Topic,
            status = session.Status.ToString(),
            resolutionSummary = session.ResolutionSummaryEncrypted is null
                ? null : _enc.Decrypt(session.ResolutionSummaryEncrypted),
            rounds = session.Rounds.OrderBy(r => r.RoundNumber).Select(r => new
            {
                roundId = r.Id,
                roundNumber = r.RoundNumber,
                status = r.Status.ToString(),
                createdAt = r.CreatedAt,
                myToken = r.Participants
                    .Where(p => p.UserId == UserId)
                    .Select(p => (Guid?)p.Token).FirstOrDefault(),
            }),
        });
    }
}

public record CreateSessionRequest([Required, MaxLength(200)] string Topic);
