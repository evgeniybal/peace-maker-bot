using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Tests;

public class RefreshTokenServiceTests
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

    private static async Task<User> SeedUserAsync(AppDbContext db)
    {
        var user = new User { EmailHash = "abc" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task Create_StoresHashedToken()
    {
        using var db = MakeDb();
        var jwt = new JwtService("super-secret-key-at-least-32-chars!!", "i", "a", 60);
        var sut = new RefreshTokenService(db, jwt);
        var user = await SeedUserAsync(db);
        var raw = await sut.CreateAsync(user.Id);
        Assert.NotEmpty(raw);
        var stored = await db.RefreshTokens.FirstAsync();
        Assert.NotEqual(raw, stored.TokenHash);
    }

    [Fact]
    public async Task ValidateAndRotate_ValidToken_ReturnsUserAndNewToken()
    {
        using var db = MakeDb();
        var jwt = new JwtService("super-secret-key-at-least-32-chars!!", "i", "a", 60);
        var sut = new RefreshTokenService(db, jwt);
        var user = await SeedUserAsync(db);
        var raw = await sut.CreateAsync(user.Id);
        var (returnedUser, newToken) = await sut.ValidateAndRotateAsync(raw);
        Assert.NotNull(returnedUser);
        Assert.NotEqual(raw, newToken);
        Assert.Equal(1, await db.RefreshTokens.CountAsync());
    }

    [Fact]
    public async Task ValidateAndRotate_InvalidToken_ReturnsNull()
    {
        using var db = MakeDb();
        var jwt = new JwtService("super-secret-key-at-least-32-chars!!", "i", "a", 60);
        var sut = new RefreshTokenService(db, jwt);
        var (user, _) = await sut.ValidateAndRotateAsync("bad-token");
        Assert.Null(user);
    }

    [Fact]
    public async Task Invalidate_RemovesToken()
    {
        using var db = MakeDb();
        var jwt = new JwtService("super-secret-key-at-least-32-chars!!", "i", "a", 60);
        var sut = new RefreshTokenService(db, jwt);
        var user = await SeedUserAsync(db);
        var raw = await sut.CreateAsync(user.Id);
        await sut.InvalidateAsync(raw);
        Assert.Equal(0, await db.RefreshTokens.CountAsync());
    }
}
