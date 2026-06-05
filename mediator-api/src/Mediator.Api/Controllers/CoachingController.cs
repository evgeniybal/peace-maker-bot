using Hangfire;
using System.Text.Json;
using Mediator.Api.Hubs;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/coaching")]
public class CoachingController : ControllerBase
{
    private readonly IRoundService _rounds;
    private readonly IAiGatewayService _ai;
    private readonly IEncryptionService _enc;
    private readonly IHubContext<SessionHub> _hub;
    private readonly IBackgroundJobClient _jobs;
    private readonly ILogger<CoachingController> _log;

    public CoachingController(IRoundService rounds, IAiGatewayService ai,
        IEncryptionService enc, IHubContext<SessionHub> hub, IBackgroundJobClient jobs,
        ILogger<CoachingController> log)
    {
        _rounds = rounds; _ai = ai; _enc = enc; _hub = hub; _jobs = jobs; _log = log;
    }

    [HttpPost("{token}/message")]
    public async Task<IActionResult> SendMessage(Guid token, [FromBody] CoachMessageRequest req)
    {
        var p = await _rounds.GetParticipantByTokenAsync(token);
        if (p is null) { _log.LogWarning("coach/message: unknown token {Token}", token); return NotFound(); }

        string wikiContext = string.Empty, historyContext = string.Empty;
        if (p.UserId.HasValue)
        {
            var ctx = await _ai.GetWikiContextAsync(
                p.UserId.Value,
                p.Round.Session?.ContactId,
                p.Round.Session?.TopicSlug ?? "");
            wikiContext = ctx.WikiContext;
            historyContext = ctx.HistoryContext;
        }

        _log.LogInformation("coach/message: round {RoundId} name={Name} dialog={Count} msgs has_wiki={Wiki}",
            p.RoundId, p.DisplayName, req.Dialog.Count, !string.IsNullOrEmpty(wikiContext));
        var response = await _ai.GetCoachResponseAsync(p.DisplayName, req.Dialog, wikiContext, historyContext, p.User?.Gender ?? "");
        await _rounds.SaveCoachingDialogAsync(token,
            _enc.Encrypt(JsonSerializer.Serialize(req.Dialog)), response.IsComplete);
        _log.LogInformation("coach/message: round {RoundId} saved, isComplete={Complete}",
            p.RoundId, response.IsComplete);
        return Ok(new { message = response.Message, isComplete = response.IsComplete });
    }

    // Returns the participant's own saved coaching state so the chat can be
    // rehydrated after a reload / lost connection mid-coaching.
    [HttpGet("{token}/dialog")]
    public async Task<IActionResult> GetDialog(Guid token)
    {
        var p = await _rounds.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();
        var dialog = p.CoachingDialogEncrypted is null
            ? new List<object>()
            : JsonSerializer.Deserialize<List<object>>(_enc.Decrypt(p.CoachingDialogEncrypted)) ?? new();
        _log.LogInformation("coach/dialog: round {RoundId} restored {Count} msgs (complete={Complete}, ready={Ready})",
            p.RoundId, dialog.Count, p.CoachingComplete, p.IsReady);
        return Ok(new
        {
            displayName = p.DisplayName,
            dialog,
            isComplete = p.CoachingComplete,
            isReady = p.IsReady,
            roundStatus = p.Round.Status.ToString(),
        });
    }

    [HttpPost("{token}/ready")]
    public async Task<IActionResult> MarkReady(Guid token, [FromBody] ReadyRequest req)
    {
        var p = await _rounds.GetParticipantByTokenAsync(token);
        if (p is null) { _log.LogWarning("coach/ready: unknown token {Token}", token); return NotFound(); }

        await _rounds.SaveCoachingDialogAsync(token,
            _enc.Encrypt(JsonSerializer.Serialize(req.FinalDialog)), coachingComplete: true);

        var bothReady = await _rounds.SetReadyAsync(token);
        _log.LogInformation("coach/ready: round {RoundId} marked ready (bothReady={Both})",
            p.RoundId, bothReady);

        foreach (var participant in p.Round.Participants)
            if (participant.Token != token)
                await _hub.Clients.Group(participant.Token.ToString())
                    .SendAsync("PartnerStatusChanged", new { isReady = true });

        if (bothReady)
        {
            foreach (var participant in p.Round.Participants)
                await _hub.Clients.Group(participant.Token.ToString())
                    .SendAsync("SynthesisStarted");

            var roundId = p.RoundId;
            _jobs.Enqueue<BackgroundJobs>(j => j.RunSynthesisAsync(roundId, null));
        }

        return Ok(new { bothReady });
    }

    // Re-run synthesis on an already-completed pair of dialogs (e.g. after a
    // failed attempt). No re-typing — the encrypted dialogs are read from the DB.
    [HttpPost("{token}/retry-synthesis")]
    public async Task<IActionResult> RetrySynthesis(Guid token)
    {
        var p = await _rounds.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();

        var ok = await _rounds.ResetForRetryAsync(p.RoundId);
        if (!ok)
        {
            _log.LogWarning("retry-synthesis: round {RoundId} not eligible for retry", p.RoundId);
            return BadRequest(new { error = "Round isn't ready for retry — both participants must have finished coaching, and reports must not already exist." });
        }
        _log.LogInformation("retry-synthesis: re-running synthesis for round {RoundId}", p.RoundId);

        foreach (var participant in p.Round.Participants)
            await _hub.Clients.Group(participant.Token.ToString()).SendAsync("SynthesisStarted");

        var roundId = p.RoundId;
        _jobs.Enqueue<BackgroundJobs>(j => j.RunSynthesisAsync(roundId, null));
        return Ok(new { retrying = true });
    }

}

public record CoachMessageRequest(List<object> Dialog);
public record ReadyRequest(List<object> FinalDialog);
