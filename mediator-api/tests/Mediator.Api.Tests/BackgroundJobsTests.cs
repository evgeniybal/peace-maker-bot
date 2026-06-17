using Hangfire;
using Mediator.Api.Data;
using Mediator.Api.Hubs;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Mediator.Api.Tests;

public class BackgroundJobsTests
{
    private static AppDbContext MakeDb()
    {
        var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);
        return db;
    }

    private static (BackgroundJobs Jobs, Mock<IAiGatewayService> Ai, Mock<IEncryptionService> Enc,
        Mock<IClientProxy> Proxy, Mock<IBackgroundJobClient> Client)
        MakeSut(AppDbContext db, string wikiBasePath = "/tmp/bj-test-wiki")
    {
        var ai = new Mock<IAiGatewayService>();
        var enc = new Mock<IEncryptionService>();
        var proxy = new Mock<IClientProxy>();
        var clients = new Mock<IHubClients>();
        clients.Setup(c => c.Group(It.IsAny<string>())).Returns(proxy.Object);
        var hub = new Mock<IHubContext<SessionHub>>();
        hub.Setup(h => h.Clients).Returns(clients.Object);
        var jobClient = new Mock<IBackgroundJobClient>();
        var config = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["WikiBasePath"] = wikiBasePath }).Build();

        var jobs = new BackgroundJobs(new RoundService(db), ai.Object, enc.Object, db,
            hub.Object, jobClient.Object, config, NullLogger<BackgroundJobs>.Instance);
        return (jobs, ai, enc, proxy, jobClient);
    }

    // Inserts users + contact + one completed round with two participants
    // and a shared output. Tokens are fixed so OrderBy(Token) puts "A" first.
    private static Round SeedCompletedRound(AppDbContext db)
    {
        var userA = new User { EmailHash = "a" };
        var userB = new User { EmailHash = "b" };
        db.Users.AddRange(userA, userB);
        var contact = new Contact
        {
            UserAId = userA.Id,
            UserBId = userB.Id,
            Status = ContactStatus.Active,
            InviteExpiresAt = DateTime.UtcNow,
        };
        db.Contacts.Add(contact);
        var session = new Session
        {
            ContactId = contact.Id,
            Topic = "Уборка",
            TopicSlug = "уборка",
            CreatedById = userA.Id,
        };
        db.Sessions.Add(session);
        var round = new Round { SessionId = session.Id, Session = session, Status = RoundStatus.ReportsReady, RoundNumber = 1 };
        round.Participants.Add(new Participant
        {
            RoundId = round.Id,
            UserId = userA.Id,
            DisplayName = "A",
            Token = Guid.Parse("00000000-0000-0000-0000-000000000001"),
            PersonalReportEncrypted = "encA",
        });
        round.Participants.Add(new Participant
        {
            RoundId = round.Id,
            UserId = userB.Id,
            DisplayName = "B",
            Token = Guid.Parse("00000000-0000-0000-0000-000000000002"),
            PersonalReportEncrypted = "encB",
        });
        round.SharedOutput = new SharedOutput { RoundId = round.Id, SharedReportEncrypted = "encS" };
        db.Rounds.Add(round);
        db.SaveChanges();
        return round;
    }

    [Fact]
    public async Task UpdateSessionWiki_NoSession_SkipsAiCall()
    {
        using var db = MakeDb();
        var round = new Round { Status = RoundStatus.ReportsReady };
        db.Rounds.Add(round);
        db.SaveChanges();
        var (jobs, ai, _, _, _) = MakeSut(db);

        await jobs.UpdateSessionWikiAsync(round.Id);

        ai.Verify(a => a.UpdateSessionWikiAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<int>(), It.IsAny<IEnumerable<(Guid, string, string)>>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateSessionWiki_FullData_CallsAiWithDecryptedReports()
    {
        using var db = MakeDb();
        var round = SeedCompletedRound(db);
        var (jobs, ai, enc, _, _) = MakeSut(db);
        enc.Setup(e => e.Decrypt("encA")).Returns("plainA");
        enc.Setup(e => e.Decrypt("encB")).Returns("plainB");
        enc.Setup(e => e.Decrypt("encS")).Returns("plainS");

        await jobs.UpdateSessionWikiAsync(round.Id);

        ai.Verify(a => a.UpdateSessionWikiAsync(round.Session!.ContactId, "уборка", "Уборка", 1,
            It.Is<IEnumerable<(Guid, string, string)>>(p =>
                p.Count() == 2 &&
                p.First().Item3 == "plainA" && p.Last().Item3 == "plainB"),
            "plainS", "A", "B"), Times.Once);
    }

    [Fact]
    public async Task UpdateSessionWiki_UnknownRound_NoThrow()
    {
        using var db = MakeDb();
        var (jobs, ai, _, _, _) = MakeSut(db);

        await jobs.UpdateSessionWikiAsync(Guid.NewGuid());

        ai.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RebuildWiki_NoRounds_NoAiCalls()
    {
        using var db = MakeDb();
        var (jobs, ai, _, _, _) = MakeSut(db);

        await jobs.RebuildWikiAsync(Guid.NewGuid(), null);

        ai.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RunSynthesis_MissingDialogs_SendsSynthesisFailed()
    {
        using var db = MakeDb();
        var round = SeedCompletedRound(db); // participants have no CoachingDialogEncrypted
        var (jobs, ai, _, proxy, _) = MakeSut(db);

        await jobs.RunSynthesisAsync(round.Id, null);

        proxy.Verify(p => p.SendCoreAsync("SynthesisFailed",
            It.IsAny<object?[]>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        ai.Verify(a => a.SynthesizeAsync(It.IsAny<List<object>>(), It.IsAny<List<object>>(),
            It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RebuildWiki_CompletedRound_ReplaysThroughAi()
    {
        using var db = MakeDb();
        var round = SeedCompletedRound(db);
        var userId = round.Participants.First().UserId!.Value;
        var (jobs, ai, enc, _, _) = MakeSut(db, wikiBasePath: Path.Combine(Path.GetTempPath(), $"bj-rebuild-{Guid.NewGuid():N}"));
        enc.Setup(e => e.Decrypt("encA")).Returns("plainA");
        enc.Setup(e => e.Decrypt("encB")).Returns("plainB");
        enc.Setup(e => e.Decrypt("encS")).Returns("plainS");

        await jobs.RebuildWikiAsync(userId, null);

        ai.Verify(a => a.UpdateSessionWikiAsync(round.Session!.ContactId, "уборка", "Уборка", 1,
            It.Is<IEnumerable<(Guid, string, string)>>(p => p.Count() == 2),
            "plainS", "A", "B"), Times.Once);
    }

    // Seeds a resolved session with two Agreed rounds (shared output + agreement on round 1)
    // and one Declined round that must be skipped by the summary job.
    private static Session SeedSessionForSummary(AppDbContext db)
    {
        var userA = new User { EmailHash = "sumA", Name = "Аня", Gender = "female" };
        var userB = new User { EmailHash = "sumB", Name = "Боря", Gender = "male" };
        db.Users.AddRange(userA, userB);
        var contact = new Contact
        {
            UserAId = userA.Id,
            UserBId = userB.Id,
            Status = ContactStatus.Active,
            InviteExpiresAt = DateTime.UtcNow,
        };
        db.Contacts.Add(contact);
        var session = new Session
        {
            ContactId = contact.Id,
            Topic = "Уборка",
            TopicSlug = "уборка",
            CreatedById = userA.Id,
            Status = SessionStatus.Resolved,
        };
        db.Sessions.Add(session);

        // Round 1: Agreed + SharedOutput + Agreement (closing)
        var round1 = new Round { SessionId = session.Id, Session = session, Status = RoundStatus.Agreed, RoundNumber = 1 };
        round1.SharedOutput = new SharedOutput { RoundId = round1.Id, SharedReportEncrypted = "encS1" };
        db.Rounds.Add(round1);
        db.Agreements.Add(new Agreement { RoundId = round1.Id, Text = "Итог раунда 1", AgreementType = "closing" });

        // Round 2: Agreed + SharedOutput, no Agreement
        var round2 = new Round { SessionId = session.Id, Session = session, Status = RoundStatus.Agreed, RoundNumber = 2 };
        round2.SharedOutput = new SharedOutput { RoundId = round2.Id, SharedReportEncrypted = "encS2" };
        db.Rounds.Add(round2);

        // Round 3: Declined — must be skipped
        var round3 = new Round { SessionId = session.Id, Session = session, Status = RoundStatus.Declined, RoundNumber = 3 };
        db.Rounds.Add(round3);

        db.SaveChanges();
        return session;
    }

    [Fact]
    public async Task GenerateSessionSummary_CollectsRoundsInOrder_StoresEncrypted()
    {
        using var db = MakeDb();
        var session = SeedSessionForSummary(db);
        var (jobs, ai, enc, _, _) = MakeSut(db);

        enc.Setup(e => e.Decrypt("encS1")).Returns("plainS1");
        enc.Setup(e => e.Decrypt("encS2")).Returns("plainS2");
        enc.Setup(e => e.Encrypt("ИТОГ")).Returns("encITOG");

        IReadOnlyList<(int RoundNumber, string SharedReport, string? Closing)>? capturedRounds = null;
        ai.Setup(a => a.GetSessionSummaryAsync(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<IReadOnlyList<(int, string, string?)>>()))
            .Callback<Guid, string, string, string, string, string, string, IReadOnlyList<(int, string, string?)>>(
                (_, _, _, _, _, _, _, rounds) => capturedRounds = rounds)
            .ReturnsAsync("ИТОГ");

        await jobs.GenerateSessionSummaryAsync(session.Id);

        var saved = await db.Sessions.FindAsync(session.Id);
        Assert.Equal("encITOG", saved!.ResolutionSummaryEncrypted);
        enc.Verify(e => e.Decrypt("encITOG"), Times.Never); // no decrypt was needed — that's for reading
        // Verify AI was called with rounds 1 and 2 in order, round 3 (Declined) excluded
        Assert.NotNull(capturedRounds);
        Assert.Equal(new[] { 1, 2 }, capturedRounds!.Select(r => r.RoundNumber));
        Assert.Equal("Итог раунда 1", capturedRounds![0].Closing);
        Assert.Null(capturedRounds![1].Closing);  // round 2 had no agreement
    }

    [Fact]
    public async Task GenerateSessionSummary_AlreadyHasSummary_Skips()
    {
        using var db = MakeDb();
        var session = SeedSessionForSummary(db);
        session.ResolutionSummaryEncrypted = "already-there";
        await db.SaveChangesAsync();
        var (jobs, ai, _, _, _) = MakeSut(db);

        await jobs.GenerateSessionSummaryAsync(session.Id);

        ai.Verify(a => a.GetSessionSummaryAsync(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<IReadOnlyList<(int, string, string?)>>()), Times.Never);
    }
}
