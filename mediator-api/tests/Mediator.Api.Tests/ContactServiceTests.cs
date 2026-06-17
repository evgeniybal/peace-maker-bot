using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Mediator.Api.Tests;

public class ContactServiceTests
{
    private static AppDbContext Db() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<User> AddUser(AppDbContext db, string name)
    {
        var u = new User { EmailHash = Guid.NewGuid().ToString(), Name = name };
        db.Users.Add(u);
        await db.SaveChangesAsync();
        return u;
    }

    [Fact]
    public async Task CreateInvite_NewUser_CreatesPendingContact()
    {
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var svc = new ContactService(db);

        var contact = await svc.CreateOrRefreshInviteAsync(olga.Id);

        Assert.Equal(ContactStatus.Pending, contact.Status);
        Assert.Equal(olga.Id, contact.UserAId);
        Assert.Null(contact.UserBId);
        Assert.True(contact.InviteExpiresAt > DateTime.UtcNow.AddHours(71));
    }

    [Fact]
    public async Task CreateInvite_Twice_RefreshesSameRow()
    {
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var svc = new ContactService(db);

        var first = await svc.CreateOrRefreshInviteAsync(olga.Id);
        var oldToken = first.InviteToken;
        var second = await svc.CreateOrRefreshInviteAsync(olga.Id);

        Assert.Equal(first.Id, second.Id);                       // same row
        Assert.NotEqual(oldToken, second.InviteToken);           // token refreshed
        Assert.Equal(1, await db.Contacts.CountAsync());
    }

    [Fact]
    public async Task CreateInvite_WithExistingActiveContact_StillAllowed()
    {
        // Many contacts per user: an Active contact must not block a new invite.
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var eduard = await AddUser(db, "Эдуард");
        db.Contacts.Add(new Contact
        {
            UserAId = olga.Id,
            UserBId = eduard.Id,
            Status = ContactStatus.Active,
            InviteExpiresAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
        var svc = new ContactService(db);

        var contact = await svc.CreateOrRefreshInviteAsync(olga.Id);
        Assert.Equal(ContactStatus.Pending, contact.Status);
        Assert.Equal(2, await db.Contacts.CountAsync());
    }

    [Fact]
    public async Task Accept_SetsUserBAndActivates()
    {
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var eduard = await AddUser(db, "Эдуард");
        var svc = new ContactService(db);
        var invite = await svc.CreateOrRefreshInviteAsync(olga.Id);

        var contact = await svc.AcceptInviteAsync(invite.InviteToken, eduard.Id);

        Assert.Equal(ContactStatus.Active, contact.Status);
        Assert.Equal(eduard.Id, contact.UserBId);
    }

    [Fact]
    public async Task Accept_OwnInvite_Throws()
    {
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var svc = new ContactService(db);
        var invite = await svc.CreateOrRefreshInviteAsync(olga.Id);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.AcceptInviteAsync(invite.InviteToken, olga.Id));
        Assert.Equal("invite_self", ex.Message);
    }

    [Fact]
    public async Task Accept_Expired_Throws()
    {
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var eduard = await AddUser(db, "Эдуард");
        var svc = new ContactService(db);
        var invite = await svc.CreateOrRefreshInviteAsync(olga.Id);
        invite.InviteExpiresAt = DateTime.UtcNow.AddHours(-1);
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.AcceptInviteAsync(invite.InviteToken, eduard.Id));
        Assert.Equal("invite_expired", ex.Message);
    }

    [Fact]
    public async Task Accept_PairAlreadyActive_IsIdempotent_DeletesPending()
    {
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var eduard = await AddUser(db, "Эдуард");
        var svc = new ContactService(db);

        var invite1 = await svc.CreateOrRefreshInviteAsync(olga.Id);
        var active = await svc.AcceptInviteAsync(invite1.InviteToken, eduard.Id);
        // Ольга sends a second link before realizing they're already linked
        var invite2 = await svc.CreateOrRefreshInviteAsync(olga.Id);

        var result = await svc.AcceptInviteAsync(invite2.InviteToken, eduard.Id);

        Assert.Equal(active.Id, result.Id);                      // existing contact returned
        Assert.Equal(1, await db.Contacts.CountAsync());         // pending row deleted
    }

    [Fact]
    public async Task GetInviteInfo_ReturnsInviterName()
    {
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var svc = new ContactService(db);
        var invite = await svc.CreateOrRefreshInviteAsync(olga.Id);

        var name = await svc.GetInviteInfoAsync(invite.InviteToken);
        Assert.Equal("Ольга", name);
    }

    [Fact]
    public async Task List_ShowsActiveAndOwnPending_NotForeignPending()
    {
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var eduard = await AddUser(db, "Эдуард");
        var yura = await AddUser(db, "Юра");
        var svc = new ContactService(db);

        var invite = await svc.CreateOrRefreshInviteAsync(olga.Id);    // olga's pending
        var c = await svc.AcceptInviteAsync(invite.InviteToken, eduard.Id); // now Active
        await svc.CreateOrRefreshInviteAsync(yura.Id);                 // foreign pending

        var olgaList = await svc.ListContactsAsync(olga.Id);
        Assert.Single(olgaList);
        Assert.Equal(c.Id, olgaList[0].Id);

        var yuraList = await svc.ListContactsAsync(yura.Id);
        Assert.Single(yuraList);                                       // own pending visible
        Assert.Equal(ContactStatus.Pending, yuraList[0].Status);
    }
}
