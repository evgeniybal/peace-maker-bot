using Mediator.Api.Hubs;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/joint")]
public class JointController : ControllerBase
{
    private readonly IRoundService _rounds;
    private readonly IAiGatewayService _ai;
    private readonly IEncryptionService _enc;
    private readonly IHubContext<SessionHub> _hub;
    private readonly ILogger<JointController> _log;

    public JointController(IRoundService rounds, IAiGatewayService ai,
        IEncryptionService enc, IHubContext<SessionHub> hub, ILogger<JointController> log)
    {
        _rounds = rounds; _ai = ai; _enc = enc; _hub = hub; _log = log;
    }

    // POST /api/joint/{token}/enter
    [HttpPost("{token}/enter")]
    public async Task<IActionResult> Enter(Guid token)
    {
        var p = await _rounds.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();

        var bothIn = await _rounds.EnterJointSessionAsync(token);
        var messages = await _rounds.GetJointMessagesAsync(p.RoundId);

        if (bothIn)
        {
            await _hub.Clients.Group(p.RoundId.ToString())
                .SendAsync("JointSessionReady");
        }

        return Ok(new
        {
            roundId = p.RoundId,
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
        var p = await _rounds.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();

        var savedMsg = await _rounds.SaveJointMessageAsync(p.RoundId, token, req.Content);
        await _hub.Clients.Group(p.RoundId.ToString())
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
            var round = await _rounds.GetRoundWithParticipantsAsync(p.RoundId);
            var parts = round.Participants.OrderBy(x => x.Token).ToList();
            var dialogA = parts.Count > 0 && parts[0].CoachingDialogEncrypted is not null
                ? System.Text.Json.JsonSerializer.Deserialize<List<object>>(_enc.Decrypt(parts[0].CoachingDialogEncrypted!))!
                : new List<object>();
            var dialogB = parts.Count > 1 && parts[1].CoachingDialogEncrypted is not null
                ? System.Text.Json.JsonSerializer.Deserialize<List<object>>(_enc.Decrypt(parts[1].CoachingDialogEncrypted!))!
                : new List<object>();

            var sharedOutput = await _rounds.GetSharedOutputAsync(p.RoundId);
            var sharedReport = sharedOutput is not null ? _enc.Decrypt(sharedOutput.SharedReportEncrypted) : "";

            var jointHistory = await _rounds.GetJointMessagesAsync(p.RoundId);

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
                var savedAi = await _rounds.SaveJointMessageAsync(p.RoundId, null, aiResponse);
                await _hub.Clients.Group(p.RoundId.ToString())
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
            _log.LogWarning(ex, "joint/message: mediator AI response failed for round {RoundId}", p.RoundId);
        }

        return NoContent();
    }

    // POST /api/joint/{token}/finish
    // Wraps up the round: AI distills the conversation into a practical closing
    // (what they understood + concrete agreements + next step), saved and pushed
    // to both participants as the round outcome.
    [HttpPost("{token}/finish")]
    public async Task<IActionResult> Finish(Guid token)
    {
        var p = await _rounds.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();

        // Idempotent: if a closing already exists, just return it.
        var existing = await _rounds.GetAgreementAsync(p.RoundId);
        if (existing is not null)
            return Ok(new { text = existing.Text });

        var round = await _rounds.GetRoundWithParticipantsAsync(p.RoundId);
        var parts = round.Participants.OrderBy(x => x.Token).ToList();
        var dialogA = parts.Count > 0 && parts[0].CoachingDialogEncrypted is not null
            ? System.Text.Json.JsonSerializer.Deserialize<List<object>>(_enc.Decrypt(parts[0].CoachingDialogEncrypted!))!
            : new List<object>();
        var dialogB = parts.Count > 1 && parts[1].CoachingDialogEncrypted is not null
            ? System.Text.Json.JsonSerializer.Deserialize<List<object>>(_enc.Decrypt(parts[1].CoachingDialogEncrypted!))!
            : new List<object>();
        var sharedOutput = await _rounds.GetSharedOutputAsync(p.RoundId);
        var sharedReport = sharedOutput is not null ? _enc.Decrypt(sharedOutput.SharedReportEncrypted) : "";
        var nameA = parts.Count > 0 ? parts[0].DisplayName : "";
        var nameB = parts.Count > 1 ? parts[1].DisplayName : "";
        var genderA = parts.Count > 0 ? parts[0].User?.Gender ?? "" : "";
        var genderB = parts.Count > 1 ? parts[1].User?.Gender ?? "" : "";
        var nameByToken = parts.ToDictionary(x => x.Token, x => x.DisplayName);
        var jointHistory = await _rounds.GetJointMessagesAsync(p.RoundId);

        _log.LogInformation("joint/finish: generating closing for round {RoundId}", p.RoundId);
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
            _log.LogError(ex, "joint/finish: AI closing failed for round {RoundId}", p.RoundId);
            return StatusCode(502, new { error = "Не удалось подвести итог. Попробуйте ещё раз." });
        }

        if (string.IsNullOrWhiteSpace(closing))
            return StatusCode(502, new { error = "Не удалось подвести итог. Попробуйте ещё раз." });

        try
        {
            await _rounds.SaveAgreementAsync(p.RoundId, closing, "closing");
        }
        catch (DbUpdateException)
        {
            // Lost a race with the partner pressing "finish" at the same time —
            // the unique index rejected our row. Use the one that landed first.
            var winner = await _rounds.GetAgreementAsync(p.RoundId);
            _log.LogInformation("joint/finish: closing race for round {RoundId}, using existing", p.RoundId);
            return Ok(new { text = winner?.Text ?? closing });
        }

        _log.LogInformation("joint/finish: closing saved for round {RoundId} ({Len} chars)",
            p.RoundId, closing.Length);
        await _hub.Clients.Group(p.RoundId.ToString())
            .SendAsync("AgreementReached", new { text = closing, agreementType = "closing" });

        return Ok(new { text = closing });
    }
}

public record JointMessageRequest(string Content);
