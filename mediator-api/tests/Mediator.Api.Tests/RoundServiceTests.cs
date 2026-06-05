using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Tests;

public class RoundServiceTests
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
    public async Task CreateAnonymousRound_ReturnsTwoParticipantsWithUniqueTokens()
    {
        using var db = MakeDb();
        var sut = new RoundService(db);
        var round = await sut.CreateAnonymousRoundAsync();
        Assert.Equal(2, round.Participants.Count);
        Assert.Equal(2, round.Participants.Select(p => p.Token).Distinct().Count());
    }

    [Fact]
    public async Task GetByToken_UnknownToken_ReturnsNull()
    {
        using var db = MakeDb();
        var sut = new RoundService(db);
        Assert.Null(await sut.GetParticipantByTokenAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task SetReady_BothReady_StatusBecomesSynthesizing()
    {
        using var db = MakeDb();
        var sut = new RoundService(db);
        var round = await sut.CreateAnonymousRoundAsync();
        var tokens = round.Participants.Select(p => p.Token).ToList();

        await sut.SetReadyAsync(tokens[0]);
        await sut.SetReadyAsync(tokens[1]);

        var updated = await db.Rounds.Include(r => r.Participants)
            .FirstAsync(r => r.Id == round.Id);
        Assert.Equal(RoundStatus.Synthesizing, updated.Status);
    }

    [Fact]
    public async Task SaveReports_AssignsReportsToCorrectParticipants()
    {
        using var db = MakeDb();
        var sut = new RoundService(db);
        var round = await sut.CreateAnonymousRoundAsync();
        var tokenA = round.Participants.ElementAt(0).Token;
        var tokenB = round.Participants.ElementAt(1).Token;

        await sut.SaveReportsAsync(round.Id, tokenA, "reportA", tokenB, "reportB",
            "shared", "[]");

        var updated = await db.Rounds.Include(r => r.Participants)
            .FirstAsync(r => r.Id == round.Id);
        Assert.Equal("reportA", updated.Participants.First(p => p.Token == tokenA).PersonalReportEncrypted);
        Assert.Equal("reportB", updated.Participants.First(p => p.Token == tokenB).PersonalReportEncrypted);
        Assert.Equal(RoundStatus.ReportsReady, updated.Status);
    }

    [Fact]
    public void RoundStatus_HasExpectedValues()
    {
        Assert.False(Enum.IsDefined(typeof(RoundStatus), "Complete"));
        Assert.True(Enum.IsDefined(typeof(RoundStatus), "ReportsReady"));
        Assert.True(Enum.IsDefined(typeof(RoundStatus), "JointSession"));
        Assert.True(Enum.IsDefined(typeof(RoundStatus), "Agreed"));
        Assert.True(Enum.IsDefined(typeof(RoundStatus), "Waiting"));
        Assert.True(Enum.IsDefined(typeof(RoundStatus), "Synthesizing"));
        Assert.True(Enum.IsDefined(typeof(RoundStatus), "Failed"));
    }

    [Fact]
    public async Task JointMessages_CanBeSavedAndQueried()
    {
        using var db = MakeDb();
        var round = await new RoundService(db).CreateAnonymousRoundAsync();

        db.JointMessages.Add(new JointMessage
        {
            RoundId = round.Id,
            SenderToken = null,
            Content = "Привет от AI"
        });
        await db.SaveChangesAsync();

        var messages = await db.JointMessages
            .Where(m => m.RoundId == round.Id)
            .ToListAsync();
        Assert.Single(messages);
        Assert.Null(messages[0].SenderToken);
        Assert.Equal("Привет от AI", messages[0].Content);
    }

    [Fact]
    public async Task Agreement_CanBeSavedAndQueried()
    {
        using var db = MakeDb();
        var round = await new RoundService(db).CreateAnonymousRoundAsync();

        db.Agreements.Add(new Agreement
        {
            RoundId = round.Id,
            Text = "Я буду предупреждать заранее",
            AgreementType = "agreed"
        });
        await db.SaveChangesAsync();

        var agreement = await db.Agreements.FirstOrDefaultAsync(a => a.RoundId == round.Id);
        Assert.NotNull(agreement);
        Assert.Equal("agreed", agreement.AgreementType);
    }

    [Fact]
    public async Task EnterJointSession_FirstParticipant_ReturnsFalse()
    {
        using var db = MakeDb();
        var sut = new RoundService(db);
        var round = await sut.CreateAnonymousRoundAsync();
        round.Status = RoundStatus.ReportsReady;
        await db.SaveChangesAsync();
        var token = round.Participants.First().Token;

        var bothIn = await sut.EnterJointSessionAsync(token);

        Assert.False(bothIn);
        var updated = await db.Rounds.FindAsync(round.Id);
        Assert.Equal(RoundStatus.JointSession, updated!.Status);
    }

    [Fact]
    public async Task EnterJointSession_BothParticipants_ReturnsTrue()
    {
        using var db = MakeDb();
        var sut = new RoundService(db);
        var round = await sut.CreateAnonymousRoundAsync();
        var tokens = round.Participants.Select(p => p.Token).ToList();

        await sut.EnterJointSessionAsync(tokens[0]);
        var bothIn = await sut.EnterJointSessionAsync(tokens[1]);

        Assert.True(bothIn);
    }

    [Fact]
    public async Task SaveJointMessage_CanBeRetrievedInOrder()
    {
        using var db = MakeDb();
        var sut = new RoundService(db);
        var round = await sut.CreateAnonymousRoundAsync();

        await sut.SaveJointMessageAsync(round.Id, null, "AI: привет");
        await sut.SaveJointMessageAsync(round.Id, round.Participants.First().Token, "Человек: привет");

        var messages = await sut.GetJointMessagesAsync(round.Id);
        Assert.Equal(2, messages.Count);
        Assert.Null(messages[0].SenderToken);
        Assert.NotNull(messages[1].SenderToken);
    }

    [Fact]
    public async Task SaveAgreement_CanBeRetrieved()
    {
        using var db = MakeDb();
        var sut = new RoundService(db);
        var round = await sut.CreateAnonymousRoundAsync();

        await sut.SaveAgreementAsync(round.Id, "Я буду предупреждать заранее", "agreed");

        var agreement = await sut.GetAgreementAsync(round.Id);
        Assert.NotNull(agreement);
        Assert.Equal("Я буду предупреждать заранее", agreement!.Text);
        Assert.Equal("agreed", agreement.AgreementType);
        var updated = await db.Rounds.FindAsync(round.Id);
        Assert.Equal(RoundStatus.Agreed, updated!.Status);
    }

    [Fact]
    public async Task Decline_WaitingRound_SetsDeclined()
    {
        using var db = MakeDb();
        var sut = new RoundService(db);
        var round = await sut.CreateAnonymousRoundAsync();
        var token = round.Participants.First().Token;

        var ok = await sut.DeclineAsync(token);

        Assert.True(ok);
        // Use AsNoTracking to bypass the EF identity cache — ExecuteUpdateAsync writes
        // directly to the DB without updating tracked entities in memory.
        var persisted = await db.Rounds.AsNoTracking().FirstAsync(r => r.Id == round.Id);
        Assert.Equal(RoundStatus.Declined, persisted.Status);
    }

    [Fact]
    public async Task Decline_NonWaitingRound_Throws()
    {
        using var db = MakeDb();
        var sut = new RoundService(db);
        var round = await sut.CreateAnonymousRoundAsync();
        round.Status = RoundStatus.ReportsReady;
        await db.SaveChangesAsync();
        var token = round.Participants.First().Token;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sut.DeclineAsync(token));
        Assert.Equal("round_not_waiting", ex.Message);
    }

    [Fact]
    public async Task Decline_UnknownToken_ReturnsFalse()
    {
        using var db = MakeDb();
        var sut = new RoundService(db);
        Assert.False(await sut.DeclineAsync(Guid.NewGuid()));
    }

    /// <summary>
    /// Regression: concurrent SetReadyAsync races past Waiting→Synthesizing before
    /// DeclineAsync runs. The atomic ExecuteUpdate must see the updated status and
    /// throw — the "loser's" decline must NOT resurrect the Synthesizing round as Declined.
    /// </summary>
    [Fact]
    public async Task Decline_SynthesizingRound_ThrowsAndStatusStaysSynthesizing()
    {
        using var db = MakeDb();
        var sut = new RoundService(db);
        var round = await sut.CreateAnonymousRoundAsync();
        // Simulate the partner's SetReadyAsync having already flipped Waiting→Synthesizing
        round.Status = RoundStatus.Synthesizing;
        await db.SaveChangesAsync();
        var token = round.Participants.First().Token;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sut.DeclineAsync(token));
        Assert.Equal("round_not_waiting", ex.Message);

        var persisted = await db.Rounds.FindAsync(round.Id);
        Assert.Equal(RoundStatus.Synthesizing, persisted!.Status);
    }
}
