using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<Participant> Participants => Set<Participant>();
    public DbSet<SharedOutput> SharedOutputs => Set<SharedOutput>();
    public DbSet<JointMessage> JointMessages => Set<JointMessage>();
    public DbSet<Agreement> Agreements => Set<Agreement>();
    public DbSet<User> Users => Set<User>();
    public DbSet<MagicLinkToken> MagicLinkTokens => Set<MagicLinkToken>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Relationship> Relationships => Set<Relationship>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Participant>()
            .HasIndex(p => p.Token).IsUnique();

        modelBuilder.Entity<Session>()
            .HasOne(s => s.SharedOutput)
            .WithOne(so => so.Session)
            .HasForeignKey<SharedOutput>(so => so.SessionId);

        modelBuilder.Entity<Session>()
            .Property(s => s.Status)
            .HasConversion<string>();

        modelBuilder.Entity<JointMessage>()
            .HasOne(m => m.Session)
            .WithMany()
            .HasForeignKey(m => m.SessionId);

        modelBuilder.Entity<Agreement>()
            .HasOne(a => a.Session)
            .WithMany()
            .HasForeignKey(a => a.SessionId);

        // One closing/agreement per session — guards against a race where both
        // participants press "finish" at once (DB rejects the duplicate insert).
        modelBuilder.Entity<Agreement>()
            .HasIndex(a => a.SessionId).IsUnique();

        modelBuilder.Entity<User>()
            .HasIndex(u => u.EmailHash).IsUnique();

        modelBuilder.Entity<Relationship>()
            .Property(r => r.Status)
            .HasConversion<string>();

        modelBuilder.Entity<Relationship>()
            .HasIndex(r => r.InviteToken).IsUnique();

        modelBuilder.Entity<Relationship>()
            .HasOne(r => r.Initiator)
            .WithMany()
            .HasForeignKey(r => r.InitiatorId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Relationship>()
            .HasOne(r => r.Partner)
            .WithMany()
            .HasForeignKey(r => r.PartnerId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<RefreshToken>()
            .HasOne(rt => rt.User)
            .WithMany()
            .HasForeignKey(rt => rt.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
