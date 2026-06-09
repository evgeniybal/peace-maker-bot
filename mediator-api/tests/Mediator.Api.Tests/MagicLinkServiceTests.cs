using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace Mediator.Api.Tests;

public class MagicLinkServiceTests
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

    [Fact]
    public async Task Create_StoresTokenWithExpiry()
    {
        using var db = MakeDb();
        var email = Mock.Of<IEmailService>();
        var users = new UserService(db);
        var sut = new MagicLinkService(db, users, email, "https://app.test");
        await sut.CreateAndSendAsync("user@test.com");
        Assert.Equal(1, await db.MagicLinkTokens.CountAsync());
        var token = await db.MagicLinkTokens.FirstAsync();
        Assert.True(token.ExpiresAt > DateTime.UtcNow);
        Assert.False(token.Used);
    }

    [Fact]
    public async Task Create_DeletesPlaintextEmailAfterUse()
    {
        using var db = MakeDb();
        var email = Mock.Of<IEmailService>();
        var users = new UserService(db);
        var sut = new MagicLinkService(db, users, email, "https://app.test");
        await sut.CreateAndSendAsync("user@test.com");
        var token = await db.MagicLinkTokens.FirstAsync();
        var (user, _) = await sut.VerifyAsync(token.Token);
        Assert.NotNull(user);
        var stored = await db.MagicLinkTokens.FirstAsync(t => t.Id == token.Id);
        Assert.Equal(string.Empty, stored.UserEmail);
        Assert.True(stored.Used);
    }

    [Fact]
    public async Task Verify_ExpiredToken_ReturnsNull()
    {
        using var db = MakeDb();
        var email = Mock.Of<IEmailService>();
        var users = new UserService(db);
        var sut = new MagicLinkService(db, users, email, "https://app.test");
        var expiredToken = new MagicLinkToken
        {
            UserEmail = "user@test.com",
            ExpiresAt = DateTime.UtcNow.AddMinutes(-1),
        };
        db.MagicLinkTokens.Add(expiredToken);
        await db.SaveChangesAsync();
        var (expiredUser, _) = await sut.VerifyAsync(expiredToken.Token);
        Assert.Null(expiredUser);
    }

    [Fact]
    public async Task Verify_UsedToken_ReturnsNull()
    {
        using var db = MakeDb();
        var email = Mock.Of<IEmailService>();
        var users = new UserService(db);
        var sut = new MagicLinkService(db, users, email, "https://app.test");
        var usedToken = new MagicLinkToken
        {
            UserEmail = "user@test.com",
            ExpiresAt = DateTime.UtcNow.AddMinutes(15),
            Used = true,
        };
        db.MagicLinkTokens.Add(usedToken);
        await db.SaveChangesAsync();
        var (usedUser, _) = await sut.VerifyAsync(usedToken.Token);
        Assert.Null(usedUser);
    }

    [Fact]
    public async Task Verify_ValidToken_ReturnsUserAndEmail()
    {
        using var db = MakeDb();
        var email = Mock.Of<IEmailService>();
        var users = new UserService(db);
        var sut = new MagicLinkService(db, users, email, "https://app.test");
        await sut.CreateAndSendAsync("admin@test.com");
        var token = await db.MagicLinkTokens.FirstAsync();
        var (user, returnedEmail) = await sut.VerifyAsync(token.Token);
        Assert.NotNull(user);
        Assert.Equal("admin@test.com", returnedEmail);
    }
}
