using Mediator.Api.Data;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Tests;

public class UserServiceTests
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
    public async Task FindOrCreate_NewEmail_CreatesUser()
    {
        using var db = MakeDb();
        var sut = new UserService(db);
        var user = await sut.FindOrCreateAsync("Test@Example.com");
        Assert.NotEqual(Guid.Empty, user.Id);
    }

    [Fact]
    public async Task FindOrCreate_SameEmailTwice_ReturnsSameUser()
    {
        using var db = MakeDb();
        var sut = new UserService(db);
        var a = await sut.FindOrCreateAsync("user@example.com");
        var b = await sut.FindOrCreateAsync("USER@EXAMPLE.COM");
        Assert.Equal(a.Id, b.Id);
    }

    [Fact]
    public async Task FindOrCreate_StoresHash_NotPlaintext()
    {
        using var db = MakeDb();
        var sut = new UserService(db);
        await sut.FindOrCreateAsync("secret@example.com");
        var stored = await db.Users.FirstAsync();
        Assert.DoesNotContain("secret", stored.EmailHash);
    }

    [Fact]
    public async Task FindById_ExistingUser_ReturnsUser()
    {
        using var db = MakeDb();
        var sut = new UserService(db);
        var created = await sut.FindOrCreateAsync("a@b.com");
        var found = await sut.FindByIdAsync(created.Id);
        Assert.NotNull(found);
        Assert.Equal(created.Id, found.Id);
    }
}
