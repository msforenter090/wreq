using Microsoft.EntityFrameworkCore;

namespace Wreq.Infrastructure.Persistence;

public sealed class WreqDbContext(DbContextOptions<WreqDbContext> options) : DbContext(options)
{
    public DbSet<WorkflowRecord> Workflows => Set<WorkflowRecord>();

    public DbSet<ProjectRecord> Projects => Set<ProjectRecord>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        // SQLite does not store whether a DateTime is UTC. All timestamps in wreq are UTC, so mark them as such when read.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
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
