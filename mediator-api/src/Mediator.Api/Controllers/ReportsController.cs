using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/reports")]
public class ReportsController : ControllerBase
{
    private readonly ISessionService _sessions;
    private readonly IEncryptionService _enc;

    public ReportsController(ISessionService sessions, IEncryptionService enc)
    {
        _sessions = sessions; _enc = enc;
    }

    [HttpGet("{token}/personal")]
    public async Task<IActionResult> GetPersonal(Guid token)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p?.PersonalReportEncrypted is null) return NotFound();
        return Ok(new { report = _enc.Decrypt(p.PersonalReportEncrypted) });
    }

    [HttpGet("{token}/shared")]
    public async Task<IActionResult> GetShared(Guid token)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();
        var shared = await _sessions.GetSharedOutputAsync(p.SessionId);
        if (shared is null) return NotFound();
        return Ok(new {
            report = _enc.Decrypt(shared.SharedReportEncrypted),
            commonThemes = shared.CommonThemesJson
        });
    }

    [HttpGet("{token}/agreement")]
    public async Task<IActionResult> GetAgreement(Guid token)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();
        var agreement = await _sessions.GetAgreementAsync(p.SessionId);
        if (agreement is null) return NotFound();
        return Ok(new { text = agreement.Text, agreementType = agreement.AgreementType, createdAt = agreement.CreatedAt });
    }
}
