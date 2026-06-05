using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Round> Rounds => Set<Round>();
    public DbSet<Participant> Participants => Set<Participant>();
    public DbSet<SharedOutput> SharedOutputs => Set<SharedOutput>();
    public DbSet<JointMessage> JointMessages => Set<JointMessage>();
    public DbSet<Agreement> Agreements => Set<Agreement>();
    public DbSet<User> Users => Set<User>();
    public DbSet<MagicLinkToken> MagicLinkTokens => Set<MagicLinkToken>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<Session> Sessions => Set<Session>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Participant>()
            .HasIndex(p => p.Token).IsUnique();

        // Prevents a race where two parallel NextRound calls produce duplicate
        // RoundNumbers for the same session. Anonymous rounds (SessionId IS NULL)
        // all have RoundNumber=1 but Postgres treats NULLs as distinct anyway;
        // the filter makes the intent explicit (EF InMemory ignores HasFilter — fine).
        modelBuilder.Entity<Round>()
            .HasIndex(r => new { r.SessionId, r.RoundNumber })
            .IsUnique()
            .HasFilter("\"SessionId\" IS NOT NULL");

        modelBuilder.Entity<Round>()
            .HasOne(r => r.SharedOutput)
            .WithOne(so => so.Round)
            .HasForeignKey<SharedOutput>(so => so.RoundId);

        modelBuilder.Entity<Round>()
            .Property(r => r.Status)
            .HasConversion<string>();

        modelBuilder.Entity<JointMessage>()
            .HasOne(m => m.Round)
            .WithMany()
            .HasForeignKey(m => m.RoundId);

        modelBuilder.Entity<Agreement>()
            .HasOne(a => a.Round)
            .WithMany()
            .HasForeignKey(a => a.RoundId);

        // One closing/agreement per round — guards against a race where both
        // participants press "finish" at once (DB rejects the duplicate insert).
        modelBuilder.Entity<Agreement>()
            .HasIndex(a => a.RoundId).IsUnique();

        modelBuilder.Entity<User>()
            .HasIndex(u => u.EmailHash).IsUnique();

        modelBuilder.Entity<Contact>()
            .Property(c => c.Status)
            .HasConversion<string>();

        modelBuilder.Entity<Contact>()
            .HasIndex(c => c.InviteToken).IsUnique();

        modelBuilder.Entity<Contact>()
            .HasOne(c => c.UserA)
            .WithMany()
            .HasForeignKey(c => c.UserAId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Contact>()
            .HasOne(c => c.UserB)
            .WithMany()
            .HasForeignKey(c => c.UserBId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Session>()
            .Property(s => s.Status)
            .HasConversion<string>();

        // Wiki folder names must be unique per contact (slug collision spec rule).
        modelBuilder.Entity<Session>()
            .HasIndex(s => new { s.ContactId, s.TopicSlug }).IsUnique();

        modelBuilder.Entity<RefreshToken>()
            .HasOne(rt => rt.User)
            .WithMany()
            .HasForeignKey(rt => rt.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
