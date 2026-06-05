using System.ComponentModel.DataAnnotations;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/rounds")]
public class RoundsController : ControllerBase
{
    private readonly IRoundService _rounds;
    public RoundsController(IRoundService rounds) => _rounds = rounds;

    [HttpPost("anonymous")]
    public async Task<IActionResult> CreateAnonymous()
    {
        var round = await _rounds.CreateAnonymousRoundAsync();
        var tokens = round.Participants.Select(p => p.Token).OrderBy(t => t).ToList();
        if (tokens.Count != 2)
            return StatusCode(500, "Round creation failed: unexpected participant count.");
        return Ok(new { roundId = round.Id, tokenA = tokens[0], tokenB = tokens[1] });
    }

    [HttpGet("{token}")]
    public async Task<IActionResult> Get(Guid token)
    {
        var p = await _rounds.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();
        return Ok(new
        {
            roundId = p.RoundId,
            token = p.Token,
            displayName = p.DisplayName,
            roundStatus = p.Round.Status.ToString(),
            isReady = p.IsReady,
        });
    }

    [HttpPut("{token}/name")]
    public async Task<IActionResult> SetName(Guid token, [FromBody] SetNameRequest req)
    {
        var found = await _rounds.SetDisplayNameAsync(token, req.DisplayName);
        return found ? NoContent() : NotFound();
    }

    [HttpPost("{token}/decline")]
    public async Task<IActionResult> Decline(Guid token)
    {
        try
        {
            var found = await _rounds.DeclineAsync(token);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException)
        {
            return Conflict(new { error = "round_not_waiting" });
        }
    }
}

public record SetNameRequest([Required, MaxLength(100)] string DisplayName);
