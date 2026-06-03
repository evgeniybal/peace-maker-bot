using Mediator.Api.Data;
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Services;

public class RelationshipService : IRelationshipService
{
    private readonly AppDbContext _db;
    public RelationshipService(AppDbContext db) => _db = db;

    public async Task<Relationship> CreateInviteAsync(Guid initiatorId)
    {
        var hasActive = await _db.Relationships.AnyAsync(r =>
            (r.InitiatorId == initiatorId || r.PartnerId == initiatorId) &&
            (r.Status == RelationshipStatus.Active || r.Status == RelationshipStatus.Pending));
        if (hasActive)
            throw new InvalidOperationException("User already has an active or pending relationship.");
        var rel = new Relationship
        {
            InitiatorId = initiatorId,
            InviteExpiresAt = DateTime.UtcNow.AddHours(72),
        };
        _db.Relationships.Add(rel);
        await _db.SaveChangesAsync();
        return rel;
    }

    public async Task<Relationship?> AcceptInviteAsync(Guid inviteToken, Guid partnerId)
    {
        var rel = await _db.Relationships.FirstOrDefaultAsync(r =>
            r.InviteToken == inviteToken && r.Status == RelationshipStatus.Pending);
        if (rel is null)
            throw new InvalidOperationException("invite_not_found");
        if (rel.InviteExpiresAt < DateTime.UtcNow)
            throw new InvalidOperationException("invite_expired");
        if (rel.InitiatorId == partnerId)
            throw new InvalidOperationException("invite_self");
        var hasActive = await _db.Relationships.AnyAsync(r =>
            (r.InitiatorId == partnerId || r.PartnerId == partnerId) &&
            (r.Status == RelationshipStatus.Active || r.Status == RelationshipStatus.Pending));
        if (hasActive)
            throw new InvalidOperationException("partner_has_relationship");
        rel.PartnerId = partnerId;
        rel.Status = RelationshipStatus.Active;
        await _db.SaveChangesAsync();
        return rel;
    }

    public async Task ArchiveAsync(Guid userId)
    {
        await _db.Relationships
            .Where(r => (r.InitiatorId == userId || r.PartnerId == userId) &&
                        (r.Status == RelationshipStatus.Active || r.Status == RelationshipStatus.Pending))
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, RelationshipStatus.Archived));
    }

    public Task<Relationship?> GetActiveAsync(Guid userId) =>
        _db.Relationships
            .Include(r => r.Initiator)
            .Include(r => r.Partner)
            .Include(r => r.Sessions).ThenInclude(s => s.Participants)
            .FirstOrDefaultAsync(r =>
                (r.InitiatorId == userId || r.PartnerId == userId) &&
                (r.Status == RelationshipStatus.Active || r.Status == RelationshipStatus.Pending));
}
