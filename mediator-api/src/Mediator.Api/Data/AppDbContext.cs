using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<Participant> Participants => Set<Participant>();
    public DbSet<SharedOutput> SharedOutputs => Set<SharedOutput>();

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
    }
}
