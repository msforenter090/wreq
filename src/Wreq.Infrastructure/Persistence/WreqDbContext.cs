using Microsoft.EntityFrameworkCore;
using Wreq.Core.Users;

namespace Wreq.Infrastructure.Persistence;

public sealed class WreqDbContext(DbContextOptions<WreqDbContext> options) : DbContext(options)
{
    public DbSet<UserRecord> Users => Set<UserRecord>();

    public DbSet<AccessTokenRecord> AccessTokens => Set<AccessTokenRecord>();

    public DbSet<WorkflowRecord> Workflows => Set<WorkflowRecord>();

    public DbSet<ProjectRecord> Projects => Set<ProjectRecord>();

    public DbSet<ItemRecord> Items => Set<ItemRecord>();

    public DbSet<ItemVersionRecord> ItemVersions => Set<ItemVersionRecord>();

    public DbSet<ItemFieldValueRecord> ItemFieldValues => Set<ItemFieldValueRecord>();

    public DbSet<LinkRecord> Links => Set<LinkRecord>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        // All timestamps are UTC and stored as INTEGER Unix milliseconds (SQLite has no date type).
        configurationBuilder.Properties<DateTime>().HaveConversion<UnixMillisecondsConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserRecord>(e =>
        {
            e.ToTable("Users");
            e.HasIndex(u => u.PublicId).IsUnique();
            e.HasIndex(u => u.Email).IsUnique();
            e.Property(u => u.Name).HasMaxLength(UserRules.MaxNameLength);
            e.Property(u => u.Email).HasMaxLength(UserRules.MaxEmailLength);
            e.HasData(new UserRecord
            {
                Id = UserRecord.SeedId,
                PublicId = SeedUser.Reference.Id,
                Name = SeedUser.Reference.Name,
                CreatedAtUtc = DateTime.UnixEpoch,
            });
        });

        modelBuilder.Entity<AccessTokenRecord>(e =>
        {
            e.ToTable("AccessTokens");
            e.HasIndex(t => t.PublicId).IsUnique();
            e.HasIndex(t => t.Hash).IsUnique();
            e.Property(t => t.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(t => t.Name).HasMaxLength(100);
            e.Property(t => t.Hash).HasMaxLength(64);
            e.HasOne(t => t.User).WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Restrict);
        });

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

        modelBuilder.Entity<ItemRecord>(e =>
        {
            e.ToTable("Items");
            e.HasIndex(i => i.PublicId).IsUnique();
            e.HasIndex(i => new { i.ProjectId, i.Type });
            e.HasIndex(i => new { i.ProjectId, i.Path });
            e.Property(i => i.Type).HasMaxLength(100);
            e.Property(i => i.Path).HasMaxLength(4096);
            e.HasOne(i => i.CreatedBy).WithMany().HasForeignKey(i => i.CreatedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(i => i.UpdatedBy).WithMany().HasForeignKey(i => i.UpdatedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(i => i.Project).WithMany().HasForeignKey(i => i.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(i => i.Versions).WithOne().HasForeignKey(v => v.ItemId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ItemVersionRecord>(e =>
        {
            e.ToTable("ItemVersions");
            e.HasKey(v => new { v.ItemId, v.Version });
            e.Property(v => v.Status).HasMaxLength(100);
            e.HasOne(v => v.CreatedBy).WithMany().HasForeignKey(v => v.CreatedById).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(v => v.Fields).WithOne().HasForeignKey(f => new { f.ItemId, f.Version }).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ItemFieldValueRecord>(e =>
        {
            e.ToTable("ItemFieldValues", t => t.HasCheckConstraint(
                "CK_ItemFieldValues_OneValue",
                "(TextValue IS NOT NULL) + (IntegerValue IS NOT NULL) + (MarkdownValue IS NOT NULL) = 1"));
            e.HasKey(f => new { f.ItemId, f.Version, f.Field });
            e.Property(f => f.Field).HasMaxLength(100);
            e.HasIndex(f => new { f.Field, f.TextValue });
            e.HasIndex(f => new { f.Field, f.IntegerValue });
        });

        modelBuilder.Entity<LinkRecord>(e =>
        {
            e.ToTable("Links");
            e.HasIndex(l => l.PublicId).IsUnique();
            // The same link can exist only once while it is active; removed links do not count.
            e.HasIndex(l => new { l.Type, l.FromItemId, l.ToItemId }).IsUnique().HasFilter("RemovedAtUtc IS NULL");
            e.HasIndex(l => l.ToItemId);
            e.Property(l => l.Type).HasMaxLength(100);
            e.HasOne(l => l.CreatedBy).WithMany().HasForeignKey(l => l.CreatedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(l => l.ReviewedBy).WithMany().HasForeignKey(l => l.ReviewedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(l => l.RemovedBy).WithMany().HasForeignKey(l => l.RemovedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ProjectRecord>().WithMany().HasForeignKey(l => l.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(l => l.FromItem).WithMany().HasForeignKey(l => l.FromItemId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(l => l.ToItem).WithMany().HasForeignKey(l => l.ToItemId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
