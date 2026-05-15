using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Tests;

public class SessionServiceTests
{
    private static AppDbContext MakeDb() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task CreateSession_ReturnsTwoParticipantsWithUniqueTokens()
    {
        using var db = MakeDb();
        var sut = new SessionService(db);
        var session = await sut.CreateSessionAsync();
        Assert.Equal(2, session.Participants.Count);
        Assert.Equal(2, session.Participants.Select(p => p.Token).Distinct().Count());
    }

    [Fact]
    public async Task GetByToken_UnknownToken_ReturnsNull()
    {
        using var db = MakeDb();
        var sut = new SessionService(db);
        Assert.Null(await sut.GetParticipantByTokenAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task SetReady_BothReady_StatusBecomesSynthesizing()
    {
        using var db = MakeDb();
        var sut = new SessionService(db);
        var session = await sut.CreateSessionAsync();
        var tokens = session.Participants.Select(p => p.Token).ToList();

        await sut.SetReadyAsync(tokens[0]);
        await sut.SetReadyAsync(tokens[1]);

        var updated = await db.Sessions.Include(s => s.Participants)
            .FirstAsync(s => s.Id == session.Id);
        Assert.Equal(SessionStatus.Synthesizing, updated.Status);
    }
}
