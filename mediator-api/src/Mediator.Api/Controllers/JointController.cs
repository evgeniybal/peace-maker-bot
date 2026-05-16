using Mediator.Api.Hubs;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/joint")]
public class JointController : ControllerBase
{
    private readonly ISessionService _sessions;
    private readonly IHubContext<SessionHub> _hub;

    public JointController(ISessionService sessions, IHubContext<SessionHub> hub)
    {
        _sessions = sessions;
        _hub = hub;
    }

    // POST /api/joint/{token}/enter
    [HttpPost("{token}/enter")]
    public async Task<IActionResult> Enter(Guid token)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();

        var bothIn = await _sessions.EnterJointSessionAsync(token);
        var messages = await _sessions.GetJointMessagesAsync(p.SessionId);

        if (bothIn)
        {
            await _hub.Clients.Group(p.SessionId.ToString())
                .SendAsync("JointSessionReady");
        }

        return Ok(new
        {
            sessionId = p.SessionId,
            bothReady = bothIn,
            messages = messages.Select(m => new
            {
                id = m.Id,
                senderToken = m.SenderToken,
                content = m.Content,
                createdAt = m.CreatedAt
            })
        });
    }

    // POST /api/joint/{token}/message
    [HttpPost("{token}/message")]
    public async Task<IActionResult> SendMessage(Guid token, [FromBody] JointMessageRequest req)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();

        await _sessions.SaveJointMessageAsync(p.SessionId, token, req.Content);
        await _hub.Clients.Group(p.SessionId.ToString())
            .SendAsync("JointMessage", new
            {
                senderToken = token,
                content = req.Content,
                createdAt = DateTime.UtcNow
            });

        return NoContent();
    }

    // POST /api/joint/{token}/agreement
    [HttpPost("{token}/agreement")]
    public async Task<IActionResult> SaveAgreement(Guid token, [FromBody] AgreementRequest req)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();

        await _sessions.SaveAgreementAsync(p.SessionId, req.Text, req.AgreementType);
        await _hub.Clients.Group(p.SessionId.ToString())
            .SendAsync("AgreementReached", new { text = req.Text, agreementType = req.AgreementType });

        return NoContent();
    }
}

public record JointMessageRequest(string Content);
public record AgreementRequest(string Text, string AgreementType);
