using Mediator.Api.Data;
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Services;

public class SessionService : ISessionService
{
    private readonly AppDbContext _db;
    public SessionService(AppDbContext db) => _db = db;

    public async Task<Session> CreateSessionAsync()
    {
        var session = new Session { Participants = [new(), new()] };
        _db.Sessions.Add(session);
        await _db.SaveChangesAsync();
        return await _db.Sessions.Include(s => s.Participants)
            .FirstAsync(s => s.Id == session.Id);
    }

    public async Task<Session> CreateSessionForRelationshipAsync(
        Guid relationshipId, Guid userAId, Guid userBId, int roundNumber)
    {
        var session = new Session
        {
            RelationshipId = relationshipId,
            RoundNumber = roundNumber,
            Participants = [
                new Participant { UserId = userAId },
                new Participant { UserId = userBId },
            ]
        };
        _db.Sessions.Add(session);
        await _db.SaveChangesAsync();
        return await _db.Sessions.Include(s => s.Participants)
            .FirstAsync(s => s.Id == session.Id);
    }

    public Task<Participant?> GetParticipantByTokenAsync(Guid token) =>
        _db.Participants
            .Include(p => p.User)
            .Include(p => p.Session)
            .ThenInclude(s => s.Participants)
            .FirstOrDefaultAsync(p => p.Token == token);

    public async Task<bool> SetDisplayNameAsync(Guid token, string name)
    {
        var p = await _db.Participants.FirstOrDefaultAsync(p => p.Token == token);
        if (p is null) return false;
        p.DisplayName = name;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task SaveCoachingDialogAsync(Guid token, string encryptedDialog, bool coachingComplete = false)
    {
        var p = await _db.Participants.FirstAsync(p => p.Token == token);
        p.CoachingDialogEncrypted = encryptedDialog;
        // Latch: once the coach signals completion it stays complete.
        if (coachingComplete) p.CoachingComplete = true;
        await _db.SaveChangesAsync();
    }

    public async Task<bool> SetReadyAsync(Guid token)
    {
        var p = await _db.Participants.Include(p => p.Session)
            .ThenInclude(s => s.Participants)
            .FirstAsync(p => p.Token == token);
        p.IsReady = true;
        await _db.SaveChangesAsync();

        // Re-query from DB to pick up concurrent writes from the partner
        var bothReady = await _db.Participants
            .Where(x => x.SessionId == p.SessionId)
            .AllAsync(x => x.IsReady);
        if (!bothReady) return false;

        // Atomic: only one concurrent request wins the Waiting→Synthesizing transition
        var updated = await _db.Sessions
            .Where(s => s.Id == p.SessionId && s.Status == SessionStatus.Waiting)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, SessionStatus.Synthesizing));
        if (updated > 0)
            p.Session.Status = SessionStatus.Synthesizing;
        return updated > 0;
    }

    public Task<Session> GetSessionWithParticipantsAsync(Guid sessionId) =>
        _db.Sessions.Include(s => s.Participants).ThenInclude(p => p.User).FirstAsync(s => s.Id == sessionId);

    public async Task SaveReportsAsync(Guid sessionId, Guid tokenA, string encReportA, Guid tokenB, string encReportB,
        string encShared, string commonThemesJson)
    {
        var session = await _db.Sessions.Include(s => s.Participants)
            .FirstAsync(s => s.Id == sessionId);
        var partA = session.Participants.First(p => p.Token == tokenA);
        var partB = session.Participants.First(p => p.Token == tokenB);
        partA.PersonalReportEncrypted = encReportA;
        partB.PersonalReportEncrypted = encReportB;
        _db.SharedOutputs.Add(new SharedOutput {
            SessionId = sessionId,
            SharedReportEncrypted = encShared,
            CommonThemesJson = commonThemesJson
        });
        session.Status = SessionStatus.ReportsReady;
        await _db.SaveChangesAsync();
    }

    public Task<SharedOutput?> GetSharedOutputAsync(Guid sessionId) =>
        _db.SharedOutputs.FirstOrDefaultAsync(so => so.SessionId == sessionId);

    public async Task MarkFailedAsync(Guid sessionId)
    {
        await _db.Sessions
            .Where(s => s.Id == sessionId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, SessionStatus.Failed));
    }

    // Re-arm a session for another synthesis attempt. Only valid when both
    // participants finished coaching (dialogs persisted); reports aren't ready yet.
    public async Task<bool> ResetForRetryAsync(Guid sessionId)
    {
        var session = await _db.Sessions.Include(s => s.Participants)
            .FirstOrDefaultAsync(s => s.Id == sessionId);
        if (session is null) return false;
        if (session.Participants.Count != 2) return false;
        if (session.Participants.Any(p => p.CoachingDialogEncrypted is null)) return false;
        // Don't clobber a session that already succeeded or moved on.
        if (session.Status is SessionStatus.ReportsReady
            or SessionStatus.JointSession or SessionStatus.Agreed) return false;

        session.Status = SessionStatus.Synthesizing;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> EnterJointSessionAsync(Guid token)
    {
        var p = await _db.Participants.FirstAsync(p => p.Token == token);
        p.IsInJointSession = true;

        var session = await _db.Sessions.FirstAsync(s => s.Id == p.SessionId);
        if (session.Status == SessionStatus.ReportsReady)
            session.Status = SessionStatus.JointSession;

        await _db.SaveChangesAsync();

        var bothIn = await _db.Participants
            .Where(x => x.SessionId == p.SessionId)
            .AllAsync(x => x.IsInJointSession);

        return bothIn;
    }

    public async Task<JointMessage> SaveJointMessageAsync(Guid sessionId, Guid? senderToken, string content)
    {
        var msg = new JointMessage
        {
            SessionId = sessionId,
            SenderToken = senderToken,
            Content = content
        };
        _db.JointMessages.Add(msg);
        await _db.SaveChangesAsync();
        return msg;
    }

    public Task<List<JointMessage>> GetJointMessagesAsync(Guid sessionId) =>
        _db.JointMessages
            .Where(m => m.SessionId == sessionId)
            .OrderBy(m => m.CreatedAt)
            .ToListAsync();

    public async Task SaveAgreementAsync(Guid sessionId, string text, string type)
    {
        _db.Agreements.Add(new Agreement
        {
            SessionId = sessionId,
            Text = text,
            AgreementType = type
        });

        var session = await _db.Sessions.FirstAsync(s => s.Id == sessionId);
        session.Status = SessionStatus.Agreed;

        await _db.SaveChangesAsync();
    }

    public Task<Agreement?> GetAgreementAsync(Guid sessionId) =>
        _db.Agreements.FirstOrDefaultAsync(a => a.SessionId == sessionId);
}
