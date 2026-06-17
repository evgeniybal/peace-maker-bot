using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/reports")]
public class ReportsController : ControllerBase
{
    private readonly IRoundService _rounds;
    private readonly IEncryptionService _enc;

    public ReportsController(IRoundService rounds, IEncryptionService enc)
    {
        _rounds = rounds; _enc = enc;
    }

    [HttpGet("{token}/personal")]
    public async Task<IActionResult> GetPersonal(Guid token)
    {
        var p = await _rounds.GetParticipantByTokenAsync(token);
        if (p?.PersonalReportEncrypted is null) return NotFound();
        return Ok(new { report = _enc.Decrypt(p.PersonalReportEncrypted) });
    }

    [HttpGet("{token}/shared")]
    public async Task<IActionResult> GetShared(Guid token)
    {
        var p = await _rounds.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();
        var shared = await _rounds.GetSharedOutputAsync(p.RoundId);
        if (shared is null) return NotFound();
        return Ok(new
        {
            report = _enc.Decrypt(shared.SharedReportEncrypted),
            commonThemes = shared.CommonThemesJson
        });
    }

    [HttpGet("{token}/agreement")]
    public async Task<IActionResult> GetAgreement(Guid token)
    {
        var p = await _rounds.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();
        var agreement = await _rounds.GetAgreementAsync(p.RoundId);
        if (agreement is null) return NotFound();
        return Ok(new { text = agreement.Text, agreementType = agreement.AgreementType, createdAt = agreement.CreatedAt });
    }

    // GET /api/reports/{token}/results — everything the round produced, in one
    // payload for the results page: MY report, shared report, closing, agreement.
    // Available from ReportsReady onward (partial until Agreed).
    [HttpGet("{token}/results")]
    public async Task<IActionResult> GetResults(Guid token)
    {
        var p = await _rounds.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();
        if (p.Round.Status is RoundStatus.Waiting or RoundStatus.Synthesizing or RoundStatus.Failed)
            return Conflict(new { error = "round_not_finished" });

        var shared = await _rounds.GetSharedOutputAsync(p.RoundId);
        var agreement = await _rounds.GetAgreementAsync(p.RoundId);

        return Ok(new
        {
            roundNumber = p.Round.RoundNumber,
            topic = p.Round.Session?.Topic,
            roundStatus = p.Round.Status.ToString(),
            personalReport = p.PersonalReportEncrypted is null
                ? null : _enc.Decrypt(p.PersonalReportEncrypted),
            sharedReport = shared is null ? null : _enc.Decrypt(shared.SharedReportEncrypted),
            closing = agreement?.AgreementType == "closing" ? agreement.Text : null,
            agreement = agreement?.AgreementType != "closing" ? agreement?.Text : null,
        });
    }
}
