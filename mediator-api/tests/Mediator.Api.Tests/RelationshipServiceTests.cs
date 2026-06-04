using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Tests;

public class RelationshipServiceTests
{
    private static AppDbContext MakeDb()
    {
        var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite("Data Source=:memory:")
                .Options);
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
        return db;
    }

    private static async Task<(User a, User b)> SeedUsersAsync(AppDbContext db)
    {
        var a = new User { EmailHash = "a" };
        var b = new User { EmailHash = "b" };
        db.Users.AddRange(a, b);
        await db.SaveChangesAsync();
        return (a, b);
    }

    [Fact]
    public async Task CreateInvite_ReturnsRelationshipWithPendingStatus()
    {
        using var db = MakeDb();
        var sut = new RelationshipService(db);
        var (a, _) = await SeedUsersAsync(db);
        var rel = await sut.CreateInviteAsync(a.Id);
        Assert.Equal(RelationshipStatus.Pending, rel.Status);
        Assert.Equal(a.Id, rel.InitiatorId);
        Assert.Null(rel.PartnerId);
    }

    [Fact]
    public async Task CreateInvite_UserAlreadyActive_Throws()
    {
        using var db = MakeDb();
        var sut = new RelationshipService(db);
        var (a, b) = await SeedUsersAsync(db);
        var rel = await sut.CreateInviteAsync(a.Id);
        await sut.AcceptInviteAsync(rel.InviteToken, b.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => sut.CreateInviteAsync(a.Id));
    }

    [Fact]
    public async Task AcceptInvite_SetsPartnerAndStatusActive()
    {
        using var db = MakeDb();
        var sut = new RelationshipService(db);
        var (a, b) = await SeedUsersAsync(db);
        var rel = await sut.CreateInviteAsync(a.Id);
        var accepted = await sut.AcceptInviteAsync(rel.InviteToken, b.Id);
        Assert.NotNull(accepted);
        Assert.Equal(b.Id, accepted!.PartnerId);
        Assert.Equal(RelationshipStatus.Active, accepted.Status);
    }

    [Fact]
    public async Task AcceptInvite_OwnInvite_ThrowsInviteSelf()
    {
        using var db = MakeDb();
        var sut = new RelationshipService(db);
        var (a, _) = await SeedUsersAsync(db);
        var rel = await sut.CreateInviteAsync(a.Id);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sut.AcceptInviteAsync(rel.InviteToken, a.Id));
        Assert.Equal("invite_self", ex.Message);
    }

    [Fact]
    public async Task GetActive_ReturnsActiveRelationshipForEitherUser()
    {
        using var db = MakeDb();
        var sut = new RelationshipService(db);
        var (a, b) = await SeedUsersAsync(db);
        var rel = await sut.CreateInviteAsync(a.Id);
        await sut.AcceptInviteAsync(rel.InviteToken, b.Id);
        Assert.NotNull(await sut.GetActiveAsync(a.Id));
        Assert.NotNull(await sut.GetActiveAsync(b.Id));
    }
}
