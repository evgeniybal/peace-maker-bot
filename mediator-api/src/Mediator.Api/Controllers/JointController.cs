using Mediator.Api.Hubs;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/joint")]
public class JointController : ControllerBase
{
    private readonly ISessionService _sessions;
    private readonly IAiGatewayService _ai;
    private readonly IEncryptionService _enc;
    private readonly IHubContext<SessionHub> _hub;

    public JointController(ISessionService sessions, IAiGatewayService ai,
        IEncryptionService enc, IHubContext<SessionHub> hub)
    {
        _sessions = sessions; _ai = ai; _enc = enc; _hub = hub;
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

        var savedMsg = await _sessions.SaveJointMessageAsync(p.SessionId, token, req.Content);
        await _hub.Clients.Group(p.SessionId.ToString())
            .SendAsync("JointMessage", new
            {
                id = savedMsg.Id,
                senderToken = token,
                content = req.Content,
                createdAt = savedMsg.CreatedAt
            });

        try
        {
            // Decrypt coaching dialogs for AI context
            var session = await _sessions.GetSessionWithParticipantsAsync(p.SessionId);
            var parts = session.Participants.OrderBy(x => x.Token).ToList();
            var dialogA = parts.Count > 0 && parts[0].CoachingDialogEncrypted is not null
                ? System.Text.Json.JsonSerializer.Deserialize<List<object>>(_enc.Decrypt(parts[0].CoachingDialogEncrypted!))!
                : new List<object>();
            var dialogB = parts.Count > 1 && parts[1].CoachingDialogEncrypted is not null
                ? System.Text.Json.JsonSerializer.Deserialize<List<object>>(_enc.Decrypt(parts[1].CoachingDialogEncrypted!))!
                : new List<object>();

            var sharedOutput = await _sessions.GetSharedOutputAsync(p.SessionId);
            var sharedReport = sharedOutput is not null ? _enc.Decrypt(sharedOutput.SharedReportEncrypted) : "";

            var jointHistory = await _sessions.GetJointMessagesAsync(p.SessionId);

            // Names so the mediator can address each person directly, and so each
            // history line is attributed to its author (not a generic "participant").
            var nameA = parts.Count > 0 ? parts[0].DisplayName : "";
            var nameB = parts.Count > 1 ? parts[1].DisplayName : "";
            var nameByToken = parts.ToDictionary(x => x.Token, x => x.DisplayName);

            var aiResponse = await _ai.GetJointMediatorResponseAsync(
                dialogA, dialogB, sharedReport,
                jointHistory.Select(m => new
                {
                    role = m.SenderToken is null ? "mediator" : "participant",
                    name = m.SenderToken is null ? "Модератор"
                        : (nameByToken.TryGetValue(m.SenderToken.Value, out var n) && !string.IsNullOrWhiteSpace(n) ? n : "Участник"),
                    content = m.Content
                } as object).ToList(),
                nameA, nameB);

            if (!string.IsNullOrEmpty(aiResponse))
            {
                var savedAi = await _sessions.SaveJointMessageAsync(p.SessionId, null, aiResponse);
                await _hub.Clients.Group(p.SessionId.ToString())
                    .SendAsync("JointMessage", new
                    {
                        id = savedAi.Id,
                        senderToken = (Guid?)null,
                        content = aiResponse,
                        createdAt = savedAi.CreatedAt
                    });
            }
        }
        catch
        {
            // AI call failed — participant message was already saved and broadcast successfully
        }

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
