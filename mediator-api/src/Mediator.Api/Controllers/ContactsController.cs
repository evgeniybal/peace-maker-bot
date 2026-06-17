using System.Security.Claims;
using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using static Mediator.Api.Models.RoundStatus;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/contacts"), Authorize]
public class ContactsController : ControllerBase
{
    private readonly IContactService _contacts;
    private readonly AppDbContext _db;
    private readonly IEncryptionService _enc;

    public ContactsController(IContactService contacts, AppDbContext db, IEncryptionService enc)
    {
        _contacts = contacts; _db = db; _enc = enc;
    }

    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue("sub")!);

    [HttpPost]
    public async Task<IActionResult> CreateInvite()
    {
        var contact = await _contacts.CreateOrRefreshInviteAsync(UserId);
        return Ok(new
        {
            contactId = contact.Id,
            inviteToken = contact.InviteToken,
            inviteExpiresAt = contact.InviteExpiresAt,
        });
    }

    // Anonymous-readable: the invitee sees the inviter's name on the confirm
    // screen BEFORE logging in.
    [HttpGet("invite/{token}"), AllowAnonymous]
    public async Task<IActionResult> GetInvite(Guid token)
    {
        try
        {
            var name = await _contacts.GetInviteInfoAsync(token);
            if (name is null) return NotFound(new { error = "invite_not_found" });
            return Ok(new { inviterName = name });
        }
        catch (InvalidOperationException)
        {
            return BadRequest(new { error = "invite_expired" });
        }
    }

    [HttpPost("accept/{token}")]
    public async Task<IActionResult> Accept(Guid token)
    {
        try
        {
            var contact = await _contacts.AcceptInviteAsync(token, UserId);
            return Ok(new { contactId = contact.Id, status = contact.Status.ToString() });
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message switch
            {
                "invite_expired" => BadRequest(new { error = "invite_expired" }),
                "invite_self" => BadRequest(new { error = "invite_self" }),
                _ => NotFound(new { error = "invite_not_found" }),
            };
        }
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var contacts = await _contacts.ListContactsAsync(UserId);
        var result = new List<object>();
        foreach (var c in contacts)
        {
            var other = c.UserAId == UserId ? c.UserB : c.UserA;
            // awaitsMe: a round in this contact's sessions is waiting on MY action.
            var awaitsMe = await _db.Rounds.AnyAsync(r =>
                r.SessionId != null && r.Session!.ContactId == c.Id &&
                r.Participants.Any(p => p.UserId == UserId &&
                    ((r.Status == Waiting && !p.CoachingComplete) ||
                     ((r.Status == ReportsReady || r.Status == JointSession) &&
                      !p.IsInJointSession))));
            var activeSessionCount = await _db.Sessions.CountAsync(s =>
                s.ContactId == c.Id && s.Status == SessionStatus.Active);
            result.Add(new
            {
                contactId = c.Id,
                otherName = other?.Name,
                otherUserId = other?.Id,
                status = c.Status.ToString(),
                inviteToken = c.Status == ContactStatus.Pending ? c.InviteToken : (Guid?)null,
                awaitsMe,
                activeSessionCount,
            });
        }
        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> Get(Guid id)
    {
        var contact = await _contacts.GetContactForUserAsync(id, UserId);
        if (contact is null) return NotFound();
        var other = contact.UserAId == UserId ? contact.UserB : contact.UserA;

        var raw = await _db.Sessions
            .Where(s => s.ContactId == id)
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => new
            {
                sessionId = s.Id,
                topic = s.Topic,
                status = s.Status.ToString(),
                createdAt = s.CreatedAt,
                roundCount = s.Rounds.Count,
                lastActivityAt = s.Rounds.Max(r => (DateTime?)r.CreatedAt) ?? s.CreatedAt,
                resolutionSummaryEncrypted = s.ResolutionSummaryEncrypted,
                currentRound = s.Rounds
                    .Where(r => r.Status == Waiting || r.Status == Synthesizing ||
                                r.Status == ReportsReady || r.Status == JointSession)
                    .Select(r => new
                    {
                        roundId = r.Id,
                        roundNumber = r.RoundNumber,
                        status = r.Status.ToString(),
                        myToken = r.Participants
                            .Where(p => p.UserId == UserId)
                            .Select(p => (Guid?)p.Token).FirstOrDefault(),
                        startedByMe = r.Participants
                            .Where(p => p.UserId == UserId)
                            .Select(p => p.CoachingComplete || p.CoachingDialogEncrypted != null)
                            .FirstOrDefault(),
                    }).FirstOrDefault(),
                rounds = s.Rounds.OrderBy(r => r.RoundNumber).Select(r => new
                {
                    roundId = r.Id,
                    roundNumber = r.RoundNumber,
                    status = r.Status.ToString(),
                    createdAt = r.CreatedAt,
                    myToken = r.Participants
                        .Where(p => p.UserId == UserId)
                        .Select(p => (Guid?)p.Token).FirstOrDefault(),
                }).ToList(),
            })
            .ToListAsync();

        var sessions = raw.Select(s => new
        {
            s.sessionId,
            s.topic,
            s.status,
            s.createdAt,
            s.roundCount,
            s.lastActivityAt,
            s.currentRound,
            s.rounds,
            resolutionSummary = s.resolutionSummaryEncrypted is null
                ? null : _enc.Decrypt(s.resolutionSummaryEncrypted),
        }).ToList();

        return Ok(new
        {
            contactId = contact.Id,
            otherName = other?.Name,
            otherUserId = other?.Id,
            status = contact.Status.ToString(),
            inviteToken = contact.Status == ContactStatus.Pending ? contact.InviteToken : (Guid?)null,
            sessions,
        });
    }
}
