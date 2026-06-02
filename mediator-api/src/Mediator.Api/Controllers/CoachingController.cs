using System.Text.Json;
using Mediator.Api.Hubs;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/coaching")]
public class CoachingController : ControllerBase
{
    private readonly ISessionService _sessions;
    private readonly IAiGatewayService _ai;
    private readonly IEncryptionService _enc;
    private readonly IHubContext<SessionHub> _hub;
    private readonly IServiceScopeFactory _scopes;

    public CoachingController(ISessionService sessions, IAiGatewayService ai,
        IEncryptionService enc, IHubContext<SessionHub> hub, IServiceScopeFactory scopes)
    {
        _sessions = sessions; _ai = ai; _enc = enc; _hub = hub; _scopes = scopes;
    }

    [HttpPost("{token}/message")]
    public async Task<IActionResult> SendMessage(Guid token, [FromBody] CoachMessageRequest req)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();
        var response = await _ai.GetCoachResponseAsync(p.DisplayName, req.Dialog);
        await _sessions.SaveCoachingDialogAsync(token,
            _enc.Encrypt(JsonSerializer.Serialize(req.Dialog)));
        return Ok(new { message = response.Message, isComplete = response.IsComplete });
    }

    [HttpPost("{token}/ready")]
    public async Task<IActionResult> MarkReady(Guid token, [FromBody] ReadyRequest req)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();

        await _sessions.SaveCoachingDialogAsync(token,
            _enc.Encrypt(JsonSerializer.Serialize(req.FinalDialog)));

        var bothReady = await _sessions.SetReadyAsync(token);

        foreach (var participant in p.Session.Participants)
            if (participant.Token != token)
                await _hub.Clients.Group(participant.Token.ToString())
                    .SendAsync("PartnerStatusChanged", new { isReady = true });

        if (bothReady)
        {
            foreach (var participant in p.Session.Participants)
                await _hub.Clients.Group(participant.Token.ToString())
                    .SendAsync("SynthesisStarted");

            var sessionId = p.SessionId;
            _ = Task.Run(() => RunSynthesisAsync(sessionId, _scopes, _hub));
        }

        return Ok(new { bothReady });
    }

    // Re-run synthesis on an already-completed pair of dialogs (e.g. after a
    // failed attempt). No re-typing — the encrypted dialogs are read from the DB.
    [HttpPost("{token}/retry-synthesis")]
    public async Task<IActionResult> RetrySynthesis(Guid token)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();

        var ok = await _sessions.ResetForRetryAsync(p.SessionId);
        if (!ok)
            return BadRequest(new { error = "Session isn't ready for retry — both participants must have finished coaching, and reports must not already exist." });

        foreach (var participant in p.Session.Participants)
            await _hub.Clients.Group(participant.Token.ToString()).SendAsync("SynthesisStarted");

        var sessionId = p.SessionId;
        _ = Task.Run(() => RunSynthesisAsync(sessionId, _scopes, _hub));
        return Ok(new { retrying = true });
    }

    private static async Task RunSynthesisAsync(
        Guid sessionId, IServiceScopeFactory scopes, IHubContext<SessionHub> hub)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var sp = scope.ServiceProvider;
            var sessions = sp.GetRequiredService<ISessionService>();
            var ai = sp.GetRequiredService<IAiGatewayService>();
            var enc = sp.GetRequiredService<IEncryptionService>();

            var session = await sessions.GetSessionWithParticipantsAsync(sessionId);
            // Sort by Token for deterministic A/B assignment regardless of EF load order
            var parts = session.Participants.OrderBy(p => p.Token).ToList();

            if (parts[0].CoachingDialogEncrypted is null || parts[1].CoachingDialogEncrypted is null)
            {
                Console.Error.WriteLine($"Synthesis aborted for {sessionId}: missing dialog data");
                foreach (var participant in session.Participants)
                    await hub.Clients.Group(participant.Token.ToString()).SendAsync("SynthesisFailed");
                return;
            }

            var tokenA = parts[0].Token;
            var tokenB = parts[1].Token;
            var dialogA = JsonSerializer.Deserialize<List<object>>(
                enc.Decrypt(parts[0].CoachingDialogEncrypted!))!;
            var dialogB = JsonSerializer.Deserialize<List<object>>(
                enc.Decrypt(parts[1].CoachingDialogEncrypted!))!;

            var result = await ai.SynthesizeAsync(dialogA, dialogB);

            if (string.IsNullOrEmpty(result.ReportA) || string.IsNullOrEmpty(result.ReportB) || string.IsNullOrEmpty(result.SharedReport))
                throw new InvalidOperationException("Synthesis returned empty reports");

            await sessions.SaveReportsAsync(sessionId,
                tokenA, enc.Encrypt(result.ReportA),
                tokenB, enc.Encrypt(result.ReportB),
                enc.Encrypt(result.SharedReport),
                result.CommonThemesJson);

            foreach (var participant in session.Participants)
                await hub.Clients.Group(participant.Token.ToString()).SendAsync("ReportsReady");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Synthesis failed for {sessionId}: {ex}");
            try
            {
                using var errScope = scopes.CreateScope();
                var errSessions = errScope.ServiceProvider.GetRequiredService<ISessionService>();
                await errSessions.MarkFailedAsync(sessionId);
                var errSession = await errSessions.GetSessionWithParticipantsAsync(sessionId);
                foreach (var participant in errSession.Participants)
                    await hub.Clients.Group(participant.Token.ToString()).SendAsync("SynthesisFailed");
            }
            catch (Exception notifyEx)
            {
                Console.Error.WriteLine($"Failure notification error for {sessionId}: {notifyEx.Message}");
            }
        }
    }
}

public record CoachMessageRequest(List<object> Dialog);
public record ReadyRequest(List<object> FinalDialog);
