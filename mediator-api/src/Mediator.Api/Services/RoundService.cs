using Mediator.Api.Data;
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Services;

public class RoundService : IRoundService
{
    private readonly AppDbContext _db;
    public RoundService(AppDbContext db) => _db = db;

    public async Task<Round> CreateAnonymousRoundAsync()
    {
        var round = new Round { Participants = [new(), new()] };
        _db.Rounds.Add(round);
        await _db.SaveChangesAsync();
        return await _db.Rounds.Include(r => r.Participants)
            .FirstAsync(r => r.Id == round.Id);
    }

    public Task<Participant?> GetParticipantByTokenAsync(Guid token) =>
        _db.Participants
            .Include(p => p.User)
            .Include(p => p.Round)
                .ThenInclude(r => r.Session)
            .Include(p => p.Round)
                .ThenInclude(r => r.Participants)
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
        var p = await _db.Participants.Include(p => p.Round)
            .ThenInclude(r => r.Participants)
            .FirstAsync(p => p.Token == token);
        p.IsReady = true;
        await _db.SaveChangesAsync();

        // Re-query from DB to pick up concurrent writes from the partner
        var bothReady = await _db.Participants
            .Where(x => x.RoundId == p.RoundId)
            .AllAsync(x => x.IsReady);
        if (!bothReady) return false;

        // Atomic: only one concurrent request wins the Waiting→Synthesizing transition
        var updated = await _db.Rounds
            .Where(r => r.Id == p.RoundId && r.Status == RoundStatus.Waiting)
            .ExecuteUpdateAsync(r => r.SetProperty(x => x.Status, RoundStatus.Synthesizing));
        if (updated > 0)
            p.Round.Status = RoundStatus.Synthesizing;
        return updated > 0;
    }

    public Task<Round> GetRoundWithParticipantsAsync(Guid roundId) =>
        _db.Rounds.Include(r => r.Participants).ThenInclude(p => p.User).FirstAsync(r => r.Id == roundId);

    public async Task SaveReportsAsync(Guid roundId, Guid tokenA, string encReportA, Guid tokenB, string encReportB,
        string encShared, string commonThemesJson)
    {
        var round = await _db.Rounds.Include(r => r.Participants)
            .FirstAsync(r => r.Id == roundId);
        var partA = round.Participants.First(p => p.Token == tokenA);
        var partB = round.Participants.First(p => p.Token == tokenB);
        partA.PersonalReportEncrypted = encReportA;
        partB.PersonalReportEncrypted = encReportB;
        _db.SharedOutputs.Add(new SharedOutput
        {
            RoundId = roundId,
            SharedReportEncrypted = encShared,
            CommonThemesJson = commonThemesJson
        });
        round.Status = RoundStatus.ReportsReady;
        await _db.SaveChangesAsync();
    }

    public Task<SharedOutput?> GetSharedOutputAsync(Guid roundId) =>
        _db.SharedOutputs.FirstOrDefaultAsync(so => so.RoundId == roundId);

    public async Task MarkFailedAsync(Guid roundId)
    {
        await _db.Rounds
            .Where(r => r.Id == roundId)
            .ExecuteUpdateAsync(r => r.SetProperty(x => x.Status, RoundStatus.Failed));
    }

    // Re-arm a round for another synthesis attempt. Only valid when both
    // participants finished coaching (dialogs persisted); reports aren't ready yet.
    public async Task<bool> ResetForRetryAsync(Guid roundId)
    {
        var round = await _db.Rounds.Include(r => r.Participants)
            .FirstOrDefaultAsync(r => r.Id == roundId);
        if (round is null) return false;
        if (round.Participants.Count != 2) return false;
        if (round.Participants.Any(p => p.CoachingDialogEncrypted is null)) return false;
        // Don't clobber a round that already succeeded or moved on.
        if (round.Status is RoundStatus.ReportsReady
            or RoundStatus.JointSession or RoundStatus.Agreed) return false;

        round.Status = RoundStatus.Synthesizing;
        await _db.SaveChangesAsync();
        return true;
    }

    // Either participant may decline: the invitee rejects the invitation, the
    // initiator cancels their own round. Only Waiting rounds — after synthesis
    // there are reports and declining is meaningless.
    // Atomic: uses a conditional ExecuteUpdate so a concurrent SetReadyAsync
    // (Waiting→Synthesizing) takes precedence; the late decline becomes a 409
    // instead of resurrecting a round that already moved past Waiting.
    public async Task<bool> DeclineAsync(Guid token)
    {
        var p = await _db.Participants.FirstOrDefaultAsync(p => p.Token == token);
        if (p is null) return false;
        var updated = await _db.Rounds
            .Where(r => r.Id == p.RoundId && r.Status == RoundStatus.Waiting)
            .ExecuteUpdateAsync(r => r.SetProperty(x => x.Status, RoundStatus.Declined));
        if (updated == 0)
            throw new InvalidOperationException("round_not_waiting");
        return true;
    }

    public async Task<bool> EnterJointSessionAsync(Guid token)
    {
        var p = await _db.Participants.FirstAsync(p => p.Token == token);
        p.IsInJointSession = true;

        var round = await _db.Rounds.FirstAsync(r => r.Id == p.RoundId);
        if (round.Status == RoundStatus.ReportsReady)
            round.Status = RoundStatus.JointSession;

        await _db.SaveChangesAsync();

        var bothIn = await _db.Participants
            .Where(x => x.RoundId == p.RoundId)
            .AllAsync(x => x.IsInJointSession);

        return bothIn;
    }

    public async Task<JointMessage> SaveJointMessageAsync(Guid roundId, Guid? senderToken, string content)
    {
        var msg = new JointMessage
        {
            RoundId = roundId,
            SenderToken = senderToken,
            Content = content
        };
        _db.JointMessages.Add(msg);
        await _db.SaveChangesAsync();
        return msg;
    }

    public Task<List<JointMessage>> GetJointMessagesAsync(Guid roundId) =>
        _db.JointMessages
            .Where(m => m.RoundId == roundId)
            .OrderBy(m => m.CreatedAt)
            .ToListAsync();

    public async Task SaveAgreementAsync(Guid roundId, string text, string type)
    {
        _db.Agreements.Add(new Agreement
        {
            RoundId = roundId,
            Text = text,
            AgreementType = type
        });

        var round = await _db.Rounds.FirstAsync(r => r.Id == roundId);
        round.Status = RoundStatus.Agreed;

        await _db.SaveChangesAsync();
    }

    public Task<Agreement?> GetAgreementAsync(Guid roundId) =>
        _db.Agreements.FirstOrDefaultAsync(a => a.RoundId == roundId);
}
