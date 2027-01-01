using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Wreq.Core.Users;
using Wreq.Infrastructure.Items;
using Wreq.Infrastructure.Links;
using Wreq.Infrastructure.Projects;
using Wreq.Infrastructure.Workflows;

namespace Wreq.Infrastructure;

public sealed class WreqDbContext(DbContextOptions<WreqDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<AccessToken> AccessTokens => Set<AccessToken>();

    public DbSet<WorkflowRow> Workflows => Set<WorkflowRow>();

    public DbSet<ProjectRow> Projects => Set<ProjectRow>();

    /// <summary>Also has the removed ones. Only for what has to know them, such as the next number.</summary>
    public DbSet<ItemRow> Items => Set<ItemRow>();

    public IQueryable<ItemRow> ActiveItems => Items.Where(i => i.RemovedAtUtc == null);

    public DbSet<ItemVersionRow> ItemVersions => Set<ItemVersionRow>();

    public DbSet<ItemFieldValueRow> ItemFieldValues => Set<ItemFieldValueRow>();

    public DbSet<StatusChangeRow> StatusChanges => Set<StatusChangeRow>();

    /// <summary>Also has the removed ones.</summary>
    public DbSet<LinkRow> Links => Set<LinkRow>();

    public IQueryable<LinkRow> ActiveLinks => Links.Where(l => l.RemovedAtUtc == null);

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

        // Everything in a project is deleted with it.
        builder.Entity<ItemRow>(item =>
        {
            item.HasIndex(i => i.PublicId).IsUnique();
            item.HasIndex(i => new { i.ProjectId, i.Type, i.Number }).IsUnique();
            item.HasOne<ProjectRow>().WithMany().HasForeignKey(i => i.ProjectId).OnDelete(DeleteBehavior.Cascade);
            item.HasOne(i => i.CreatedBy).WithMany().HasForeignKey(i => i.CreatedById).OnDelete(DeleteBehavior.Restrict);
            item.HasOne(i => i.UpdatedBy).WithMany().HasForeignKey(i => i.UpdatedById).OnDelete(DeleteBehavior.Restrict);
            item.HasOne<User>().WithMany().HasForeignKey(i => i.RemovedById).OnDelete(DeleteBehavior.Restrict);
            item.ToTable(table => table.HasCheckConstraint(
                "CK_Items_Removed", "(RemovedAtUtc IS NULL) = (RemovedById IS NULL)"));
        });

        builder.Entity<ItemVersionRow>(version =>
        {
            version.HasKey(v => new { v.ItemId, v.Version });
            version.HasOne<ItemRow>().WithMany(i => i.Versions).HasForeignKey(v => v.ItemId).OnDelete(DeleteBehavior.Cascade);
            version.HasOne(v => v.CreatedBy).WithMany().HasForeignKey(v => v.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ItemFieldValueRow>(value =>
        {
            value.HasKey(f => new { f.ItemId, f.Version, f.Field });
            value.HasOne<ItemVersionRow>()
                .WithMany(v => v.Fields)
                .HasForeignKey(f => new { f.ItemId, f.Version })
                .OnDelete(DeleteBehavior.Cascade);
            value.ToTable(table => table.HasCheckConstraint(
                "CK_ItemFieldValues_OneValue",
                "(TextValue IS NOT NULL) + (IntegerValue IS NOT NULL) + (MarkdownValue IS NOT NULL) = 1"));
        });

        builder.Entity<StatusChangeRow>(change =>
        {
            change.HasOne<ItemVersionRow>()
                .WithMany()
                .HasForeignKey(c => new { c.ItemId, c.Version })
                .OnDelete(DeleteBehavior.Cascade);
            change.HasOne(c => c.ChangedBy).WithMany().HasForeignKey(c => c.ChangedById).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<LinkRow>(link =>
        {
            link.HasIndex(l => l.PublicId).IsUnique();

            // Only one active link of a type between two items, also when two requests arrive at the same moment.
            link.HasIndex(l => new { l.FromItemId, l.ToItemId, l.Type }).IsUnique().HasFilter("RemovedAtUtc IS NULL");

            // The one above does not have the removed links. Without this one, deleting an item would look through all links.
            link.HasIndex(l => l.FromItemId);
            link.HasOne(l => l.From).WithMany().HasForeignKey(l => l.FromItemId).OnDelete(DeleteBehavior.Cascade);
            link.HasOne(l => l.To).WithMany().HasForeignKey(l => l.ToItemId).OnDelete(DeleteBehavior.Cascade);
            link.HasOne(l => l.CreatedBy).WithMany().HasForeignKey(l => l.CreatedById).OnDelete(DeleteBehavior.Restrict);
            link.HasOne(l => l.ReviewedBy).WithMany().HasForeignKey(l => l.ReviewedById).OnDelete(DeleteBehavior.Restrict);
            link.HasOne<User>().WithMany().HasForeignKey(l => l.RemovedById).OnDelete(DeleteBehavior.Restrict);
            link.ToTable(table =>
            {
                table.HasCheckConstraint("CK_Links_Items", "FromItemId <> ToItemId");
                table.HasCheckConstraint("CK_Links_Reviewed", "(ReviewedAtUtc IS NULL) = (ReviewedById IS NULL)");
                table.HasCheckConstraint("CK_Links_Removed", "(RemovedAtUtc IS NULL) = (RemovedById IS NULL)");
            });
        });

        TextSearch.Declare(builder);
    }

    /// <summary>Times are stored as whole numbers: milliseconds since 1970, always in UTC.</summary>
    private sealed class UtcMilliseconds() : ValueConverter<DateTime, long>(
        time => new DateTimeOffset(time).ToUnixTimeMilliseconds(),
        milliseconds => DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).UtcDateTime);
}
