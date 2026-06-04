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
    private readonly ILogger<CoachingController> _log;

    public CoachingController(ISessionService sessions, IAiGatewayService ai,
        IEncryptionService enc, IHubContext<SessionHub> hub, IServiceScopeFactory scopes,
        ILogger<CoachingController> log)
    {
        _sessions = sessions; _ai = ai; _enc = enc; _hub = hub; _scopes = scopes; _log = log;
    }

    [HttpPost("{token}/message")]
    public async Task<IActionResult> SendMessage(Guid token, [FromBody] CoachMessageRequest req)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) { _log.LogWarning("coach/message: unknown token {Token}", token); return NotFound(); }

        string wikiContext = string.Empty, historyContext = string.Empty;
        if (p.UserId.HasValue)
        {
            var ctx = await _ai.GetWikiContextAsync(p.UserId.Value, p.Session.RelationshipId);
            wikiContext = ctx.WikiContext;
            historyContext = ctx.HistoryContext;
        }

        _log.LogInformation("coach/message: session {SessionId} name={Name} dialog={Count} msgs has_wiki={Wiki}",
            p.SessionId, p.DisplayName, req.Dialog.Count, !string.IsNullOrEmpty(wikiContext));
        var response = await _ai.GetCoachResponseAsync(p.DisplayName, req.Dialog, wikiContext, historyContext, p.User?.Gender ?? "");
        await _sessions.SaveCoachingDialogAsync(token,
            _enc.Encrypt(JsonSerializer.Serialize(req.Dialog)), response.IsComplete);
        _log.LogInformation("coach/message: session {SessionId} saved, isComplete={Complete}",
            p.SessionId, response.IsComplete);
        return Ok(new { message = response.Message, isComplete = response.IsComplete });
    }

    // Returns the participant's own saved coaching state so the chat can be
    // rehydrated after a reload / lost connection mid-coaching.
    [HttpGet("{token}/dialog")]
    public async Task<IActionResult> GetDialog(Guid token)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();
        var dialog = p.CoachingDialogEncrypted is null
            ? new List<object>()
            : JsonSerializer.Deserialize<List<object>>(_enc.Decrypt(p.CoachingDialogEncrypted)) ?? new();
        _log.LogInformation("coach/dialog: session {SessionId} restored {Count} msgs (complete={Complete}, ready={Ready})",
            p.SessionId, dialog.Count, p.CoachingComplete, p.IsReady);
        return Ok(new
        {
            displayName = p.DisplayName,
            dialog,
            isComplete = p.CoachingComplete,
            isReady = p.IsReady,
            sessionStatus = p.Session.Status.ToString(),
        });
    }

    [HttpPost("{token}/ready")]
    public async Task<IActionResult> MarkReady(Guid token, [FromBody] ReadyRequest req)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) { _log.LogWarning("coach/ready: unknown token {Token}", token); return NotFound(); }

        await _sessions.SaveCoachingDialogAsync(token,
            _enc.Encrypt(JsonSerializer.Serialize(req.FinalDialog)), coachingComplete: true);

        var bothReady = await _sessions.SetReadyAsync(token);
        _log.LogInformation("coach/ready: session {SessionId} marked ready (bothReady={Both})",
            p.SessionId, bothReady);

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
        {
            _log.LogWarning("retry-synthesis: session {SessionId} not eligible for retry", p.SessionId);
            return BadRequest(new { error = "Session isn't ready for retry — both participants must have finished coaching, and reports must not already exist." });
        }
        _log.LogInformation("retry-synthesis: re-running synthesis for session {SessionId}", p.SessionId);

        foreach (var participant in p.Session.Participants)
            await _hub.Clients.Group(participant.Token.ToString()).SendAsync("SynthesisStarted");

        var sessionId = p.SessionId;
        _ = Task.Run(() => RunSynthesisAsync(sessionId, _scopes, _hub));
        return Ok(new { retrying = true });
    }

    private static async Task RunSynthesisAsync(
        Guid sessionId, IServiceScopeFactory scopes, IHubContext<SessionHub> hub)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Synthesis");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var sessions = sp.GetRequiredService<ISessionService>();
            var ai = sp.GetRequiredService<IAiGatewayService>();
            var enc = sp.GetRequiredService<IEncryptionService>();

            log.LogInformation("synthesis START for session {SessionId}", sessionId);
            var session = await sessions.GetSessionWithParticipantsAsync(sessionId);
            // Sort by Token for deterministic A/B assignment regardless of EF load order
            var parts = session.Participants.OrderBy(p => p.Token).ToList();

            if (parts[0].CoachingDialogEncrypted is null || parts[1].CoachingDialogEncrypted is null)
            {
                log.LogError("synthesis ABORTED for session {SessionId}: missing dialog data", sessionId);
                foreach (var participant in session.Participants)
                    await hub.Clients.Group(participant.Token.ToString()).SendAsync("SynthesisFailed");
                return;
            }

            var tokenA = parts[0].Token;
            var tokenB = parts[1].Token;
            var nameA = parts[0].DisplayName;
            var nameB = parts[1].DisplayName;
            var dialogA = JsonSerializer.Deserialize<List<object>>(
                enc.Decrypt(parts[0].CoachingDialogEncrypted!))!;
            var dialogB = JsonSerializer.Deserialize<List<object>>(
                enc.Decrypt(parts[1].CoachingDialogEncrypted!))!;

            log.LogInformation("synthesis calling AI for session {SessionId} (A={A} msgs, B={B} msgs)",
                sessionId, dialogA.Count, dialogB.Count);
            var result = await ai.SynthesizeAsync(dialogA, dialogB, nameA, nameB);

            if (string.IsNullOrEmpty(result.ReportA) || string.IsNullOrEmpty(result.ReportB) || string.IsNullOrEmpty(result.SharedReport))
                throw new InvalidOperationException("Synthesis returned empty reports");

            await sessions.SaveReportsAsync(sessionId,
                tokenA, enc.Encrypt(result.ReportA),
                tokenB, enc.Encrypt(result.ReportB),
                enc.Encrypt(result.SharedReport),
                result.CommonThemesJson);

            // Fire-and-forget wiki update — best-effort, does not block synthesis flow
            if (session.RelationshipId.HasValue &&
                parts[0].UserId.HasValue && parts[1].UserId.HasValue)
            {
                var wikiRelId = session.RelationshipId.Value;
                var wikiRound = session.RoundNumber;
                var wikiParts = new[]
                {
                    (parts[0].UserId.Value, parts[0].DisplayName, result.ReportA),
                    (parts[1].UserId.Value, parts[1].DisplayName, result.ReportB),
                };
                _ = ai.UpdateSessionWikiAsync(wikiRelId, wikiRound, wikiParts, result.SharedReport, nameA, nameB)
                    .ContinueWith(t => log.LogError(t.Exception,
                        "wiki update FAILED for session {SessionId} rel={RelId}",
                        sessionId, wikiRelId),
                        TaskContinuationOptions.OnlyOnFaulted);
            }

            log.LogInformation("synthesis DONE for session {SessionId} in {Sec:0.0}s — reports saved",
                sessionId, sw.Elapsed.TotalSeconds);
            foreach (var participant in session.Participants)
                await hub.Clients.Group(participant.Token.ToString()).SendAsync("ReportsReady");
        }
        catch (Exception ex)
        {
            log.LogError(ex, "synthesis FAILED for session {SessionId} after {Sec:0.0}s",
                sessionId, sw.Elapsed.TotalSeconds);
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
                log.LogError(notifyEx, "synthesis failure-notification error for session {SessionId}", sessionId);
            }
        }
    }
}

public record CoachMessageRequest(List<object> Dialog);
public record ReadyRequest(List<object> FinalDialog);
