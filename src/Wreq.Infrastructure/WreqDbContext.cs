using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Wreq.Core.Users;
using Wreq.Infrastructure.Projects;
using Wreq.Infrastructure.Workflows;

namespace Wreq.Infrastructure;

public sealed class WreqDbContext(DbContextOptions<WreqDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<AccessToken> AccessTokens => Set<AccessToken>();

    public DbSet<WorkflowRow> Workflows => Set<WorkflowRow>();

    public DbSet<ProjectRow> Projects => Set<ProjectRow>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder) =>
        builder.Properties<DateTime>().HaveConversion<UtcMilliseconds>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<User>(user =>
        {
            user.HasIndex(u => u.PublicId).IsUnique();
            user.HasIndex(u => u.EmailKey).IsUnique();
        });

        builder.Entity<AccessToken>(token =>
        {
            token.HasIndex(t => t.PublicId).IsUnique();
            token.HasIndex(t => t.SecretHash).IsUnique();

            // A user is never deleted, only made inactive.
            token.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Restrict);
            token.ToTable(table => table.HasCheckConstraint(
                "CK_AccessTokens_Kind", "(Kind = 1 AND Name IS NULL) OR (Kind = 2 AND Name IS NOT NULL)"));
        });

        builder.Entity<WorkflowRow>(workflow =>
        {
            // This also decides which one of two uploads at the same moment gets the next version.
            workflow.HasIndex(w => new { w.Name, w.Version }).IsUnique();
            workflow.HasOne(w => w.CreatedBy).WithMany().HasForeignKey(w => w.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ProjectRow>(project =>
        {
            project.HasIndex(p => p.Key).IsUnique();
            project.HasOne(p => p.Workflow).WithMany().HasForeignKey(p => p.WorkflowId).OnDelete(DeleteBehavior.Restrict);
            project.HasOne(p => p.CreatedBy).WithMany().HasForeignKey(p => p.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });
    }

    /// <summary>Times are stored as whole numbers: milliseconds since 1970, always in UTC.</summary>
    private sealed class UtcMilliseconds() : ValueConverter<DateTime, long>(
        time => new DateTimeOffset(time).ToUnixTimeMilliseconds(),
        milliseconds => DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).UtcDateTime);
}
