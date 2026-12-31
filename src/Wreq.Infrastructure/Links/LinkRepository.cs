using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Wreq.Core.Links;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Infrastructure.Links;

public sealed class LinkRepository(WreqDbContext db) : ILinkRepository
{
    private static readonly Expression<Func<LinkRow, Link>> _toLink = l => new Link(
        l.Id,
        l.PublicId,
        l.Type,
        new LinkEnd(
            l.From.Id,
            l.From.PublicId,
            l.From.Type,
            l.From.Number,
            l.From.Versions
                .Where(v => v.Version == l.From.CurrentVersion)
                .SelectMany(v => v.Fields)
                .Single(f => f.Field == ItemType.TitleField).TextValue!,
            l.From.CurrentVersion,
            l.From.Versions.Single(v => v.Version == l.From.CurrentVersion).Status,
            l.From.Revision),
        new LinkEnd(
            l.To.Id,
            l.To.PublicId,
            l.To.Type,
            l.To.Number,
            l.To.Versions
                .Where(v => v.Version == l.To.CurrentVersion)
                .SelectMany(v => v.Fields)
                .Single(f => f.Field == ItemType.TitleField).TextValue!,
            l.To.CurrentVersion,
            l.To.Versions.Single(v => v.Version == l.To.CurrentVersion).Status,
            l.To.Revision),
        l.ReviewedVersion,
        l.CreatedAtUtc,
        new UserRef(l.CreatedBy.PublicId, l.CreatedBy.Name),
        l.ReviewedAtUtc,
        l.ReviewedBy == null ? null : new UserRef(l.ReviewedBy.PublicId, l.ReviewedBy.Name));

    private IQueryable<LinkRow> Active => db.Links.Where(l => l.RemovedAtUtc == null);

    public async Task<IReadOnlyList<Link>> ListAsync(int projectId, string? type, int? itemId, CancellationToken ct) =>
        await Active
            .Where(l => l.From.ProjectId == projectId
                && (type == null || l.Type == type)
                && (itemId == null || l.FromItemId == itemId || l.ToItemId == itemId))
            .OrderBy(l => l.Id)
            .Select(_toLink)
            .ToListAsync(ct);

    public Task<Link?> FindAsync(int projectId, Guid publicId, CancellationToken ct) =>
        Active.Where(l => l.From.ProjectId == projectId && l.PublicId == publicId).Select(_toLink).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<LinkEnd>> FindEndsAsync(
        int projectId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) => await db.Items

        // As one parameter, because a list of any length can be given, and a statement can only have so many of them.
        .Where(i => i.ProjectId == projectId && EF.Parameter(itemIds).Contains(i.PublicId))
        .Select(i => new LinkEnd(
            i.Id,
            i.PublicId,
            i.Type,
            i.Number,
            i.Versions
                .Where(v => v.Version == i.CurrentVersion)
                .SelectMany(v => v.Fields)
                .Single(f => f.Field == ItemType.TitleField).TextValue!,
            i.CurrentVersion,
            i.Versions.Single(v => v.Version == i.CurrentVersion).Status,
            i.Revision))
        .ToListAsync(ct);

    public async Task<LinkAddition> AddAsync(NewLink link, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.Items.CountAsync(i => i.Id == link.FromItemId || i.Id == link.ToItemId, ct) < 2)
        {
            return new LinkAddition(null, Exists: false);
        }

        var row = new LinkRow
        {
            PublicId = link.PublicId,
            Type = link.Type,
            FromItemId = link.FromItemId,
            ToItemId = link.ToItemId,
            ReviewedVersion = link.ReviewedVersion,
            CreatedAtUtc = link.CreatedAtUtc,
            CreatedById = link.CreatedById,
        };
        db.Links.Add(row);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.IsTaken(nameof(db.Links), nameof(LinkRow.ToItemId)))
        {
            return new LinkAddition(null, Exists: true);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }

        await transaction.CommitAsync(ct);
        return new LinkAddition(row.Id, Exists: false);
    }

    public async Task<LinkRemoval> RemoveAsync(RemovedLink link, CancellationToken ct)
    {
        // The transaction has the write lock from its start. So when the last two links are removed at the same moment, the second
        // request sees what the first one has done.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var stored = await Active
            .Where(l => l.Id == link.LinkId)
            .Select(l => new { l.Type, l.FromItemId })
            .SingleOrDefaultAsync(ct);
        if (stored is null)
        {
            return LinkRemoval.NotFound;
        }

        if (link.IsRequired
            && !await Active.AnyAsync(
                l => l.Id != link.LinkId && l.Type == stored.Type && l.FromItemId == stored.FromItemId, ct))
        {
            return LinkRemoval.IsLastRequired;
        }

        await db.Links.Where(l => l.Id == link.LinkId).ExecuteUpdateAsync(
            row => row
                .SetProperty(l => l.RemovedAtUtc, link.RemovedAtUtc)
                .SetProperty(l => l.RemovedById, link.RemovedById),
            ct);
        await transaction.CommitAsync(ct);
        return LinkRemoval.Removed;
    }

    public async Task<bool> ReviewAsync(ReviewedLink link, CancellationToken ct) => await Active
        .Where(l => l.Id == link.LinkId
            && l.To.Id == link.TargetItemId
            && l.To.Revision == link.TargetRevision)
        .ExecuteUpdateAsync(
            row => row
                .SetProperty(l => l.ReviewedVersion, link.Version)
                .SetProperty(l => l.ReviewedAtUtc, link.ReviewedAtUtc)
                .SetProperty(l => l.ReviewedById, link.ReviewedById),
            ct) > 0;
}
