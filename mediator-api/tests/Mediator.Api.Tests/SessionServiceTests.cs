using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Tests;

public class SessionServiceTests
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

    [Fact]
    public async Task SaveReports_AssignsReportsToCorrectParticipants()
    {
        using var db = MakeDb();
        var sut = new SessionService(db);
        var session = await sut.CreateSessionAsync();
        var tokenA = session.Participants.ElementAt(0).Token;
        var tokenB = session.Participants.ElementAt(1).Token;

        await sut.SaveReportsAsync(session.Id, tokenA, "reportA", tokenB, "reportB",
            "shared", "[]");

        var updated = await db.Sessions.Include(s => s.Participants)
            .FirstAsync(s => s.Id == session.Id);
        Assert.Equal("reportA", updated.Participants.First(p => p.Token == tokenA).PersonalReportEncrypted);
        Assert.Equal("reportB", updated.Participants.First(p => p.Token == tokenB).PersonalReportEncrypted);
        Assert.Equal(SessionStatus.ReportsReady, updated.Status);
    }

    [Fact]
    public void SessionStatus_HasExpectedValues()
    {
        Assert.False(Enum.IsDefined(typeof(SessionStatus), "Complete"));
        Assert.True(Enum.IsDefined(typeof(SessionStatus), "ReportsReady"));
        Assert.True(Enum.IsDefined(typeof(SessionStatus), "JointSession"));
        Assert.True(Enum.IsDefined(typeof(SessionStatus), "Agreed"));
        Assert.True(Enum.IsDefined(typeof(SessionStatus), "Waiting"));
        Assert.True(Enum.IsDefined(typeof(SessionStatus), "Synthesizing"));
        Assert.True(Enum.IsDefined(typeof(SessionStatus), "Failed"));
    }

    [Fact]
    public async Task JointMessages_CanBeSavedAndQueried()
    {
        using var db = MakeDb();
        var session = await new SessionService(db).CreateSessionAsync();

        db.JointMessages.Add(new JointMessage
        {
            SessionId = session.Id,
            SenderToken = null,
            Content = "Привет от AI"
        });
        await db.SaveChangesAsync();

        var messages = await db.JointMessages
            .Where(m => m.SessionId == session.Id)
            .ToListAsync();
        Assert.Single(messages);
        Assert.Null(messages[0].SenderToken);
        Assert.Equal("Привет от AI", messages[0].Content);
    }

    [Fact]
    public async Task Agreement_CanBeSavedAndQueried()
    {
        using var db = MakeDb();
        var session = await new SessionService(db).CreateSessionAsync();

        db.Agreements.Add(new Agreement
        {
            SessionId = session.Id,
            Text = "Я буду предупреждать заранее",
            AgreementType = "agreed"
        });
        await db.SaveChangesAsync();

        var agreement = await db.Agreements.FirstOrDefaultAsync(a => a.SessionId == session.Id);
        Assert.NotNull(agreement);
        Assert.Equal("agreed", agreement.AgreementType);
    }

    [Fact]
    public async Task EnterJointSession_FirstParticipant_ReturnsFalse()
    {
        using var db = MakeDb();
        var sut = new SessionService(db);
        var session = await sut.CreateSessionAsync();
        session.Status = SessionStatus.ReportsReady;
        await db.SaveChangesAsync();
        var token = session.Participants.First().Token;

        var bothIn = await sut.EnterJointSessionAsync(token);

        Assert.False(bothIn);
        var updated = await db.Sessions.FindAsync(session.Id);
        Assert.Equal(SessionStatus.JointSession, updated!.Status);
    }

    [Fact]
    public async Task EnterJointSession_BothParticipants_ReturnsTrue()
    {
        using var db = MakeDb();
        var sut = new SessionService(db);
        var session = await sut.CreateSessionAsync();
        var tokens = session.Participants.Select(p => p.Token).ToList();

        await sut.EnterJointSessionAsync(tokens[0]);
        var bothIn = await sut.EnterJointSessionAsync(tokens[1]);

        Assert.True(bothIn);
    }

    [Fact]
    public async Task SaveJointMessage_CanBeRetrievedInOrder()
    {
        using var db = MakeDb();
        var sut = new SessionService(db);
        var session = await sut.CreateSessionAsync();

        await sut.SaveJointMessageAsync(session.Id, null, "AI: привет");
        await sut.SaveJointMessageAsync(session.Id, session.Participants.First().Token, "Человек: привет");

        var messages = await sut.GetJointMessagesAsync(session.Id);
        Assert.Equal(2, messages.Count);
        Assert.Null(messages[0].SenderToken);
        Assert.NotNull(messages[1].SenderToken);
    }

    [Fact]
    public async Task SaveAgreement_CanBeRetrieved()
    {
        using var db = MakeDb();
        var sut = new SessionService(db);
        var session = await sut.CreateSessionAsync();

        await sut.SaveAgreementAsync(session.Id, "Я буду предупреждать заранее", "agreed");

        var agreement = await sut.GetAgreementAsync(session.Id);
        Assert.NotNull(agreement);
        Assert.Equal("Я буду предупреждать заранее", agreement!.Text);
        Assert.Equal("agreed", agreement.AgreementType);
        var updated = await db.Sessions.FindAsync(session.Id);
        Assert.Equal(SessionStatus.Agreed, updated!.Status);
    }
}
