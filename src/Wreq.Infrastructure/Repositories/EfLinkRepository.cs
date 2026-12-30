using Microsoft.EntityFrameworkCore;
using Wreq.Core.Links;
using Wreq.Core.Users;
using Wreq.Infrastructure.Persistence;

namespace Wreq.Infrastructure.Repositories;

internal sealed class EfLinkRepository(WreqDbContext db) : ILinkRepository
{
    public async Task<bool> TryAddAsync(NewLink link, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(link);
        var projectId = await db.Projects.Where(p => p.Key == link.ProjectKey).Select(p => (int?)p.Id).SingleOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"Project '{link.ProjectKey}' does not exist.");
        var from = await ItemIdAsync(projectId, link.From, ct);
        var to = await ItemIdAsync(projectId, link.To, ct);

        var record = new LinkRecord
        {
            PublicId = link.Id,
            ProjectId = projectId,
            Type = link.Type,
            FromItemId = from,
            ToItemId = to,
            ReviewedToVersion = link.ReviewedToVersion,
            CreatedAtUtc = link.CreatedAtUtc,
            CreatedById = await db.UserIdAsync(link.CreatedBy, ct),
        };
        db.Links.Add(record);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException)
        {
            // Unique index on (Type, FromItemId, ToItemId) for active links: this link already exists.
            db.Entry(record).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<StoredLink?> GetAsync(string projectKey, Guid id, CancellationToken ct = default) =>
        await ToModel(Active(projectKey).Where(l => l.PublicId == id), projectKey).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<StoredLink>> ListAsync(string projectKey, Guid? item, string? type, CancellationToken ct = default)
    {
        var links = Active(projectKey);
        if (item is { } itemId)
        {
            links = links.Where(l => l.FromItem.PublicId == itemId || l.ToItem.PublicId == itemId);
        }

        if (type is not null)
        {
            links = links.Where(l => l.Type == type);
        }

        return await ToModel(links.OrderBy(l => l.CreatedAtUtc).ThenBy(l => l.Id), projectKey).ToListAsync(ct);
    }

    public async Task<bool> SetReviewedAsync(
        string projectKey, Guid id, int version, string initialStatus, DateTime reviewedAtUtc, UserReference reviewedBy, CancellationToken ct = default)
    {
        // The write lock is taken when the transaction starts, so the target cannot change between the check and the write.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var record = await Active(projectKey).SingleOrDefaultAsync(l => l.PublicId == id && l.ToItem.CurrentVersion == version, ct);
        if (record is null ||
            !await db.ItemVersions.AnyAsync(v => v.ItemId == record.ToItemId && v.Version == version && v.Status != initialStatus, ct))
        {
            return false;
        }

        record.ReviewedToVersion = version;
        record.ReviewedAtUtc = reviewedAtUtc;
        record.ReviewedById = await db.UserIdAsync(reviewedBy, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<LinkRemoval> RemoveAsync(
        string projectKey, Guid id, bool keepOne, DateTime removedAtUtc, UserReference removedBy, CancellationToken ct = default)
    {
        // SQLite takes the write lock when the transaction starts, so two removals cannot both leave "the other one".
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var record = await Active(projectKey).SingleOrDefaultAsync(l => l.PublicId == id, ct);
        if (record is null)
        {
            return LinkRemoval.NotFound;
        }

        if (keepOne && !await Active(projectKey).AnyAsync(l => l.FromItemId == record.FromItemId && l.Type == record.Type && l.Id != record.Id, ct))
        {
            return LinkRemoval.LastOne;
        }

        record.RemovedAtUtc = removedAtUtc;
        record.RemovedById = await db.UserIdAsync(removedBy, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return LinkRemoval.Removed;
    }

    private IQueryable<LinkRecord> Active(string projectKey)
    {
        var projectIds = db.Projects.Where(p => p.Key == projectKey).Select(p => p.Id);
        return db.Links.Where(l => l.RemovedAtUtc == null && projectIds.Contains(l.ProjectId));
    }

    private async Task<int> ItemIdAsync(int projectId, Guid publicId, CancellationToken ct) =>
        await db.Items.Where(i => i.PublicId == publicId && i.ProjectId == projectId).Select(i => (int?)i.Id).SingleOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"Item {publicId} does not exist in the project.");

    // Filter and sort on LinkRecord first: EF Core cannot translate a Where or OrderBy after this projection.
    private static IQueryable<StoredLink> ToModel(IQueryable<LinkRecord> links, string projectKey) =>
        links.AsNoTracking().Select(l => new StoredLink(
            l.PublicId,
            projectKey,
            l.Type,
            new LinkEnd(l.FromItem.PublicId, l.FromItem.Type, l.FromItem.CurrentVersion),
            new LinkEnd(l.ToItem.PublicId, l.ToItem.Type, l.ToItem.CurrentVersion),
            l.ReviewedToVersion,
            l.CreatedAtUtc,
            new UserReference(l.CreatedBy.PublicId, l.CreatedBy.Name),
            l.ReviewedAtUtc,
            l.ReviewedBy == null ? null : new UserReference(l.ReviewedBy.PublicId, l.ReviewedBy.Name)));
}
