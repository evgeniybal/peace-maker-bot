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
                .UseSqlite("Data Source=:memory:")
                .Options);
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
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

        var jobs = new BackgroundJobs(new SessionService(db), ai.Object, enc.Object, db,
            hub.Object, jobClient.Object, config, NullLogger<BackgroundJobs>.Instance);
        return (jobs, ai, enc, proxy, jobClient);
    }

    // Inserts users + relationship + one completed session with two participants
    // and a shared output. Tokens are fixed so OrderBy(Token) puts "A" first.
    private static Session SeedCompletedSession(AppDbContext db)
    {
        var userA = new User { EmailHash = "a" };
        var userB = new User { EmailHash = "b" };
        db.Users.AddRange(userA, userB);
        var rel = new Relationship
        {
            InitiatorId = userA.Id, PartnerId = userB.Id,
            Status = RelationshipStatus.Active, InviteExpiresAt = DateTime.UtcNow,
        };
        db.Relationships.Add(rel);
        var session = new Session { RelationshipId = rel.Id, Status = SessionStatus.ReportsReady, RoundNumber = 1 };
        session.Participants.Add(new Participant
        {
            SessionId = session.Id, UserId = userA.Id, DisplayName = "A",
            Token = Guid.Parse("00000000-0000-0000-0000-000000000001"),
            PersonalReportEncrypted = "encA",
        });
        session.Participants.Add(new Participant
        {
            SessionId = session.Id, UserId = userB.Id, DisplayName = "B",
            Token = Guid.Parse("00000000-0000-0000-0000-000000000002"),
            PersonalReportEncrypted = "encB",
        });
        session.SharedOutput = new SharedOutput { SessionId = session.Id, SharedReportEncrypted = "encS" };
        db.Sessions.Add(session);
        db.SaveChanges();
        return session;
    }

    [Fact]
    public async Task UpdateSessionWiki_NoRelationship_SkipsAiCall()
    {
        using var db = MakeDb();
        var session = new Session { Status = SessionStatus.ReportsReady };
        db.Sessions.Add(session);
        db.SaveChanges();
        var (jobs, ai, _, _, _) = MakeSut(db);

        await jobs.UpdateSessionWikiAsync(session.Id);

        ai.Verify(a => a.UpdateSessionWikiAsync(It.IsAny<Guid>(), It.IsAny<int>(),
            It.IsAny<IEnumerable<(Guid, string, string)>>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateSessionWiki_FullData_CallsAiWithDecryptedReports()
    {
        using var db = MakeDb();
        var session = SeedCompletedSession(db);
        var (jobs, ai, enc, _, _) = MakeSut(db);
        enc.Setup(e => e.Decrypt("encA")).Returns("plainA");
        enc.Setup(e => e.Decrypt("encB")).Returns("plainB");
        enc.Setup(e => e.Decrypt("encS")).Returns("plainS");

        await jobs.UpdateSessionWikiAsync(session.Id);

        ai.Verify(a => a.UpdateSessionWikiAsync(session.RelationshipId!.Value, 1,
            It.Is<IEnumerable<(Guid, string, string)>>(p =>
                p.Count() == 2 &&
                p.First().Item3 == "plainA" && p.Last().Item3 == "plainB"),
            "plainS", "A", "B"), Times.Once);
    }

    [Fact]
    public async Task UpdateSessionWiki_UnknownSession_NoThrow()
    {
        using var db = MakeDb();
        var (jobs, ai, _, _, _) = MakeSut(db);

        await jobs.UpdateSessionWikiAsync(Guid.NewGuid());

        ai.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RebuildWiki_NoSessions_NoAiCalls()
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
        var session = SeedCompletedSession(db); // participants have no CoachingDialogEncrypted
        var (jobs, ai, _, proxy, _) = MakeSut(db);

        await jobs.RunSynthesisAsync(session.Id, null);

        proxy.Verify(p => p.SendCoreAsync("SynthesisFailed",
            It.IsAny<object?[]>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        ai.Verify(a => a.SynthesizeAsync(It.IsAny<List<object>>(), It.IsAny<List<object>>(),
            It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RebuildWiki_CompletedSession_ReplaysThroughAi()
    {
        using var db = MakeDb();
        var session = SeedCompletedSession(db);
        var userId = session.Participants.First().UserId!.Value;
        var (jobs, ai, enc, _, _) = MakeSut(db, wikiBasePath: Path.Combine(Path.GetTempPath(), $"bj-rebuild-{Guid.NewGuid():N}"));
        enc.Setup(e => e.Decrypt("encA")).Returns("plainA");
        enc.Setup(e => e.Decrypt("encB")).Returns("plainB");
        enc.Setup(e => e.Decrypt("encS")).Returns("plainS");

        await jobs.RebuildWikiAsync(userId, null);

        ai.Verify(a => a.UpdateSessionWikiAsync(session.RelationshipId!.Value, 1,
            It.Is<IEnumerable<(Guid, string, string)>>(p => p.Count() == 2),
            "plainS", "A", "B"), Times.Once);
    }
}
