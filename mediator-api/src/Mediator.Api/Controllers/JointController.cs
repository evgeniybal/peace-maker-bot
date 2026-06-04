using Mediator.Api.Hubs;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/joint")]
public class JointController : ControllerBase
{
    private readonly ISessionService _sessions;
    private readonly IAiGatewayService _ai;
    private readonly IEncryptionService _enc;
    private readonly IHubContext<SessionHub> _hub;
    private readonly ILogger<JointController> _log;

    public JointController(ISessionService sessions, IAiGatewayService ai,
        IEncryptionService enc, IHubContext<SessionHub> hub, ILogger<JointController> log)
    {
        _sessions = sessions; _ai = ai; _enc = enc; _hub = hub; _log = log;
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
            var genderA = parts.Count > 0 ? parts[0].User?.Gender ?? "" : "";
            var genderB = parts.Count > 1 ? parts[1].User?.Gender ?? "" : "";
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
                nameA, nameB, genderA, genderB);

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
        catch (Exception ex)
        {
            // AI call failed — participant message was already saved and broadcast,
            // so the chat keeps working; just record why the mediator stayed silent.
            _log.LogWarning(ex, "joint/message: mediator AI response failed for session {SessionId}", p.SessionId);
        }

        return NoContent();
    }

    // POST /api/joint/{token}/finish
    // Wraps up the session: AI distills the conversation into a practical closing
    // (what they understood + concrete agreements + next step), saved and pushed
    // to both participants as the session outcome.
    [HttpPost("{token}/finish")]
    public async Task<IActionResult> Finish(Guid token)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();

        // Idempotent: if a closing already exists, just return it.
        var existing = await _sessions.GetAgreementAsync(p.SessionId);
        if (existing is not null)
            return Ok(new { text = existing.Text });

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
        var nameA = parts.Count > 0 ? parts[0].DisplayName : "";
        var nameB = parts.Count > 1 ? parts[1].DisplayName : "";
        var genderA = parts.Count > 0 ? parts[0].User?.Gender ?? "" : "";
        var genderB = parts.Count > 1 ? parts[1].User?.Gender ?? "" : "";
        var nameByToken = parts.ToDictionary(x => x.Token, x => x.DisplayName);
        var jointHistory = await _sessions.GetJointMessagesAsync(p.SessionId);

        _log.LogInformation("joint/finish: generating closing for session {SessionId}", p.SessionId);
        string closing;
        try
        {
            closing = await _ai.GenerateSessionClosingAsync(
                dialogA, dialogB, sharedReport,
                jointHistory.Select(m => new
                {
                    role = m.SenderToken is null ? "mediator" : "participant",
                    name = m.SenderToken is null ? "Модератор"
                        : (nameByToken.TryGetValue(m.SenderToken.Value, out var n) && !string.IsNullOrWhiteSpace(n) ? n : "Участник"),
                    content = m.Content
                } as object).ToList(),
                nameA, nameB, genderA, genderB);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "joint/finish: AI closing failed for session {SessionId}", p.SessionId);
            return StatusCode(502, new { error = "Не удалось подвести итог. Попробуйте ещё раз." });
        }

        if (string.IsNullOrWhiteSpace(closing))
            return StatusCode(502, new { error = "Не удалось подвести итог. Попробуйте ещё раз." });

        try
        {
            await _sessions.SaveAgreementAsync(p.SessionId, closing, "closing");
        }
        catch (DbUpdateException)
        {
            // Lost a race with the partner pressing "finish" at the same time —
            // the unique index rejected our row. Use the one that landed first.
            var winner = await _sessions.GetAgreementAsync(p.SessionId);
            _log.LogInformation("joint/finish: closing race for session {SessionId}, using existing", p.SessionId);
            return Ok(new { text = winner?.Text ?? closing });
        }

        _log.LogInformation("joint/finish: closing saved for session {SessionId} ({Len} chars)",
            p.SessionId, closing.Length);
        await _hub.Clients.Group(p.SessionId.ToString())
            .SendAsync("AgreementReached", new { text = closing, agreementType = "closing" });

        return Ok(new { text = closing });
    }
}

public record JointMessageRequest(string Content);
