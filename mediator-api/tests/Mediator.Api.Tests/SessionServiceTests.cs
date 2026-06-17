using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Mediator.Api.Tests;

public class SessionServiceTests
{
    private static AppDbContext Db() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<(User a, User b, Contact c)> Pair(AppDbContext db)
    {
        var a = new User { EmailHash = Guid.NewGuid().ToString(), Name = "Ольга" };
        var b = new User { EmailHash = Guid.NewGuid().ToString(), Name = "Эдуард" };
        db.Users.AddRange(a, b);
        var c = new Contact
        {
            UserAId = a.Id,
            UserBId = b.Id,
            Status = ContactStatus.Active,
            InviteExpiresAt = DateTime.UtcNow,
        };
        db.Contacts.Add(c);
        await db.SaveChangesAsync();
        return (a, b, c);
    }

    [Fact]
    public async Task Create_MakesSessionRound1AndTwoNamedParticipants()
    {
        using var db = Db();
        var (a, b, c) = await Pair(db);
        var svc = new SessionService(db);

        var (session, round) = await svc.CreateSessionAsync(c.Id, a.Id, "Уборка");

        Assert.Equal("Уборка", session.Topic);
        Assert.Equal("уборка", session.TopicSlug);
        Assert.Equal(SessionStatus.Active, session.Status);
        Assert.Equal(a.Id, session.CreatedById);
        Assert.Equal(1, round.RoundNumber);
        Assert.Equal(2, round.Participants.Count);
        Assert.Contains(round.Participants, p => p.UserId == a.Id && p.DisplayName == "Ольга");
        Assert.Contains(round.Participants, p => p.UserId == b.Id && p.DisplayName == "Эдуард");
    }

    [Fact]
    public async Task Create_DuplicateTopic_GetsSuffixedSlug()
    {
        using var db = Db();
        var (a, _, c) = await Pair(db);
        var svc = new SessionService(db);

        await svc.CreateSessionAsync(c.Id, a.Id, "Уборка");
        var (second, _) = await svc.CreateSessionAsync(c.Id, a.Id, "уборка!");

        Assert.Equal("уборка-2", second.TopicSlug);
    }

    [Fact]
    public async Task Create_TripleDuplicateTopic_GivesSlugsUborka1_2_3()
    {
        using var db = Db();
        var (a, _, c) = await Pair(db);
        var svc = new SessionService(db);

        // Three sessions with the same normalised base slug → уборка / уборка-2 / уборка-3.
        var (first, _) = await svc.CreateSessionAsync(c.Id, a.Id, "Уборка");
        var (second, _) = await svc.CreateSessionAsync(c.Id, a.Id, "уборка!");
        var (third, _) = await svc.CreateSessionAsync(c.Id, a.Id, "УБОРКА");

        Assert.Equal("уборка", first.TopicSlug);
        Assert.Equal("уборка-2", second.TopicSlug);
        Assert.Equal("уборка-3", third.TopicSlug);
    }

    [Fact]
    public async Task Create_NotAMember_Throws()
    {
        using var db = Db();
        var (_, _, c) = await Pair(db);
        var outsider = new User { EmailHash = Guid.NewGuid().ToString() };
        db.Users.Add(outsider);
        await db.SaveChangesAsync();
        var svc = new SessionService(db);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.CreateSessionAsync(c.Id, outsider.Id, "Тема"));
        Assert.Equal("not_a_member", ex.Message);
    }

    [Fact]
    public async Task NextRound_AfterAgreed_IncrementsNumber()
    {
        using var db = Db();
        var (a, _, c) = await Pair(db);
        var svc = new SessionService(db);
        var (session, round1) = await svc.CreateSessionAsync(c.Id, a.Id, "Уборка");
        round1.Status = RoundStatus.Agreed;
        await db.SaveChangesAsync();

        var round2 = await svc.CreateNextRoundAsync(session.Id, a.Id);

        Assert.Equal(2, round2.RoundNumber);
        Assert.Equal(2, round2.Participants.Count);
    }

    [Fact]
    public async Task NextRound_WhileRoundInProgress_Throws()
    {
        using var db = Db();
        var (a, _, c) = await Pair(db);
        var svc = new SessionService(db);
        var (session, _) = await svc.CreateSessionAsync(c.Id, a.Id, "Уборка"); // round 1 Waiting

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.CreateNextRoundAsync(session.Id, a.Id));
        Assert.Equal("round_in_progress", ex.Message);
    }

    [Fact]
    public async Task Resolve_WithFinishedRounds_Succeeds_ThenNoNewRounds()
    {
        using var db = Db();
        var (a, _, c) = await Pair(db);
        var svc = new SessionService(db);
        var (session, round1) = await svc.CreateSessionAsync(c.Id, a.Id, "Уборка");
        round1.Status = RoundStatus.Agreed;
        await db.SaveChangesAsync();

        await svc.ResolveAsync(session.Id, a.Id);
        Assert.Equal(SessionStatus.Resolved,
            (await db.Sessions.FindAsync(session.Id))!.Status);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.CreateNextRoundAsync(session.Id, a.Id));
        Assert.Equal("session_resolved", ex.Message);
    }

    [Fact]
    public async Task Resolve_WhileRoundInProgress_Throws()
    {
        using var db = Db();
        var (a, _, c) = await Pair(db);
        var svc = new SessionService(db);
        var (session, _) = await svc.CreateSessionAsync(c.Id, a.Id, "Уборка");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.ResolveAsync(session.Id, a.Id));
        Assert.Equal("round_in_progress", ex.Message);
    }

    [Fact]
    public async Task NextRound_AfterDeclined_IsAllowed()
    {
        using var db = Db();
        var (a, _, c) = await Pair(db);
        var svc = new SessionService(db);
        var (session, round1) = await svc.CreateSessionAsync(c.Id, a.Id, "Уборка");
        round1.Status = RoundStatus.Declined;
        await db.SaveChangesAsync();

        var round2 = await svc.CreateNextRoundAsync(session.Id, a.Id);
        Assert.Equal(2, round2.RoundNumber);
    }
}
