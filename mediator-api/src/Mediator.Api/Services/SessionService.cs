using Mediator.Api.Data;
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Services;

public class SessionService : ISessionService
{
    private readonly AppDbContext _db;
    public SessionService(AppDbContext db) => _db = db;

    private static readonly RoundStatus[] InProgress =
        [RoundStatus.Waiting,
            RoundStatus.Synthesizing,
            RoundStatus.ReportsReady,
            RoundStatus.JointSession];

    public async Task<(Session Session, Round Round)> CreateSessionAsync(
        Guid contactId, Guid userId, string topic)
    {
        var contact = await _db.Contacts
            .Include(c => c.UserA).Include(c => c.UserB)
            .FirstOrDefaultAsync(c => c.Id == contactId &&
                c.Status == ContactStatus.Active &&
                (c.UserAId == userId || c.UserBId == userId));
        if (contact is null)
            throw new InvalidOperationException("not_a_member");

        // Slug uniqueness per contact: «уборка» again next month → «уборка-2».
        // Computed ONCE here and stored — the wiki folder name must never drift.
        var baseSlug = Slug.Make(topic);
        if (baseSlug.Length == 0) baseSlug = "тема";
        var taken = await _db.Sessions
            .Where(s => s.ContactId == contactId)
            .Select(s => s.TopicSlug)
            .ToListAsync();
        var slug = baseSlug;
        for (var n = 2; taken.Contains(slug); n++)
            slug = $"{baseSlug}-{n}";

        Session BuildSession(string chosenSlug)
        {
            var s = new Session
            {
                ContactId = contactId,
                Topic = topic.Trim(),
                TopicSlug = chosenSlug,
                CreatedById = userId,
            };
            return s;
        }

        var session = BuildSession(slug);
        var round = NewRound(session, 1, contact);
        _db.Sessions.Add(session);
        _db.Rounds.Add(round);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Race: a parallel request claimed the same slug between our read and
            // our save. Clear the failed entities, re-read taken slugs, recompute
            // the suffix, and retry ONCE. If the second attempt also fails, rethrow.
            _db.ChangeTracker.Clear();

            var takenNow = await _db.Sessions
                .Where(s => s.ContactId == contactId)
                .Select(s => s.TopicSlug)
                .ToListAsync();
            var slugNow = baseSlug;
            for (var n = 2; takenNow.Contains(slugNow); n++)
                slugNow = $"{baseSlug}-{n}";

            session = BuildSession(slugNow);
            round = NewRound(session, 1, contact);
            _db.Sessions.Add(session);
            _db.Rounds.Add(round);
            await _db.SaveChangesAsync(); // rethrows if it fails again
        }
        return (session, round);
    }

    public async Task<Round> CreateNextRoundAsync(Guid sessionId, Guid userId)
    {
        var session = await LoadMemberSessionAsync(sessionId, userId);
        if (session.Status == SessionStatus.Resolved)
            throw new InvalidOperationException("session_resolved");
        if (session.Rounds.Any(r => InProgress.Contains(r.Status)))
            throw new InvalidOperationException("round_in_progress");

        var number = session.Rounds.Count == 0
            ? 1 : session.Rounds.Max(r => r.RoundNumber) + 1;
        var round = NewRound(session, number, session.Contact);
        _db.Rounds.Add(round);
        await _db.SaveChangesAsync();
        return round;
    }

    public async Task ResolveAsync(Guid sessionId, Guid userId)
    {
        var session = await LoadMemberSessionAsync(sessionId, userId);
        if (session.Rounds.Any(r => InProgress.Contains(r.Status)))
            throw new InvalidOperationException("round_in_progress");
        session.Status = SessionStatus.Resolved;
        await _db.SaveChangesAsync();
    }

    public Task<Session?> GetSessionForUserAsync(Guid sessionId, Guid userId) =>
        _db.Sessions
            .Include(s => s.Contact)
            .Include(s => s.Rounds).ThenInclude(r => r.Participants)
            .FirstOrDefaultAsync(s => s.Id == sessionId &&
                (s.Contact.UserAId == userId || s.Contact.UserBId == userId));

    private async Task<Session> LoadMemberSessionAsync(Guid sessionId, Guid userId)
    {
        var session = await _db.Sessions
            .Include(s => s.Contact).ThenInclude(c => c.UserA)
            .Include(s => s.Contact).ThenInclude(c => c.UserB)
            .Include(s => s.Rounds)
            .FirstOrDefaultAsync(s => s.Id == sessionId &&
                (s.Contact.UserAId == userId || s.Contact.UserBId == userId));
        return session ?? throw new InvalidOperationException("not_a_member");
    }

    // Both participants are created up front with UserIds and profile names —
    // the partner's token exists immediately so "Присоединиться" works.
    private static Round NewRound(Session session, int number, Contact contact) =>
        new()
        {
            Session = session,
            RoundNumber = number,
            Participants =
            [
                new Participant { UserId = contact.UserAId, DisplayName = contact.UserA?.Name ?? "" },
                new Participant { UserId = contact.UserBId, DisplayName = contact.UserB?.Name ?? "" },
            ],
        };
}
