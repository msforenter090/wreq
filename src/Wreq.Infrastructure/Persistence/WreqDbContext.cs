using Microsoft.EntityFrameworkCore;

namespace Wreq.Infrastructure.Persistence;

public sealed class WreqDbContext(DbContextOptions<WreqDbContext> options) : DbContext(options)
{
    public DbSet<WorkflowRecord> Workflows => Set<WorkflowRecord>();

    public DbSet<ProjectRecord> Projects => Set<ProjectRecord>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        // All timestamps are UTC and stored as INTEGER Unix milliseconds (SQLite has no date type).
        configurationBuilder.Properties<DateTime>().HaveConversion<UnixMillisecondsConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WorkflowRecord>(e =>
        {
            e.ToTable("Workflows");
            e.Property(w => w.Name).HasMaxLength(100);
            e.Property(w => w.Hash).HasMaxLength(64);
            e.HasIndex(w => new { w.Name, w.Version }).IsUnique();
        });

        modelBuilder.Entity<ProjectRecord>(e =>
        {
            e.ToTable("Projects");
            e.Property(p => p.Key).HasMaxLength(10);
            e.Property(p => p.Name).HasMaxLength(200);
            e.HasIndex(p => p.Key).IsUnique();
            e.HasOne(p => p.Workflow).WithMany().HasForeignKey(p => p.WorkflowId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
