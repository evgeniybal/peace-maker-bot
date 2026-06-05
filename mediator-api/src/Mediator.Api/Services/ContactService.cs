using Mediator.Api.Data;
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Services;

public class ContactService : IContactService
{
    private readonly AppDbContext _db;
    public ContactService(AppDbContext db) => _db = db;

    // Link invites carry no addressee, so a second simultaneous pending invite
    // would be indistinguishable from the first — refresh the existing row.
    public async Task<Contact> CreateOrRefreshInviteAsync(Guid userId)
    {
        var pending = await _db.Contacts.FirstOrDefaultAsync(c =>
            c.UserAId == userId && c.UserBId == null && c.Status == ContactStatus.Pending);
        if (pending is null)
        {
            pending = new Contact { UserAId = userId };
            _db.Contacts.Add(pending);
        }
        pending.InviteToken = Guid.NewGuid();
        pending.InviteExpiresAt = DateTime.UtcNow.AddHours(72);
        await _db.SaveChangesAsync();
        return pending;
    }

    public async Task<string?> GetInviteInfoAsync(Guid inviteToken)
    {
        var contact = await _db.Contacts
            .Include(c => c.UserA)
            .FirstOrDefaultAsync(c => c.InviteToken == inviteToken &&
                                      c.Status == ContactStatus.Pending);
        if (contact is null) return null;
        if (contact.InviteExpiresAt < DateTime.UtcNow)
            throw new InvalidOperationException("invite_expired");
        return contact.UserA.Name ?? "Пользователь";
    }

    public async Task<Contact> AcceptInviteAsync(Guid inviteToken, Guid userId)
    {
        var contact = await _db.Contacts.FirstOrDefaultAsync(c =>
            c.InviteToken == inviteToken && c.Status == ContactStatus.Pending);
        if (contact is null)
            throw new InvalidOperationException("invite_not_found");
        if (contact.InviteExpiresAt < DateTime.UtcNow)
            throw new InvalidOperationException("invite_expired");
        if (contact.UserAId == userId)
            throw new InvalidOperationException("invite_self");

        // One contact per pair: if these two are already linked, the new invite
        // is litter — drop it and return the existing contact (idempotent accept).
        var existing = await _db.Contacts.FirstOrDefaultAsync(c =>
            c.Status == ContactStatus.Active &&
            ((c.UserAId == contact.UserAId && c.UserBId == userId) ||
             (c.UserAId == userId && c.UserBId == contact.UserAId)));
        if (existing is not null)
        {
            _db.Contacts.Remove(contact);
            await _db.SaveChangesAsync();
            return existing;
        }

        contact.UserBId = userId;
        contact.Status = ContactStatus.Active;
        await _db.SaveChangesAsync();
        return contact;
    }

    // Active contacts where I'm either side, plus my own outstanding pending invite.
    // A foreign pending invite (no UserB yet) is invisible to anyone but its creator.
    public Task<List<Contact>> ListContactsAsync(Guid userId) =>
        _db.Contacts
            .Include(c => c.UserA)
            .Include(c => c.UserB)
            .Where(c => (c.Status == ContactStatus.Active &&
                         (c.UserAId == userId || c.UserBId == userId)) ||
                        (c.Status == ContactStatus.Pending && c.UserAId == userId))
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync();

    public Task<Contact?> GetContactForUserAsync(Guid contactId, Guid userId) =>
        _db.Contacts
            .Include(c => c.UserA)
            .Include(c => c.UserB)
            .FirstOrDefaultAsync(c => c.Id == contactId &&
                (c.UserAId == userId || c.UserBId == userId));
}
