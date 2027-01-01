using Microsoft.EntityFrameworkCore;
using Wreq.Core.Links;
using Wreq.Core.Seeding;
using Wreq.Infrastructure.Items;
using Wreq.Infrastructure.Links;
using Wreq.Infrastructure.Projects;

namespace Wreq.Infrastructure.Seeding;

public sealed class SeedRepository(WreqDbContext db, ILinkRepository links) : ISeedRepository
{
    public async Task<bool> AddAsync(SeededProject seed, CancellationToken ct)
    {
        // The transaction has the write lock from its start, so what is checked here stays true until the end.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var project = seed.Project;
        var existingId = await db.Projects.Where(p => p.Key == project.Key).Select(p => (int?)p.Id).SingleOrDefaultAsync(ct);
        if (existingId != seed.ExistingId || await db.Items.AnyAsync(i => i.ProjectId == existingId, ct))
        {
            return false;
        }

        try
        {
            var projectId = existingId ?? await AddProjectAsync(seed, ct);
            var items = seed.Items.Select(item => ItemRow.New(
                projectId,
                item.PublicId,
                item.Type,
                item.Number,
                item.Path,
                item.Status,
                isOpen: item.Status == item.InitialStatus,
                item.Fields,
                project.CreatedAtUtc,
                project.CreatedById)).ToList();
            db.Items.AddRange(items);
            await db.SaveChangesAsync(ct);

            // Now the items have their ids.
            db.StatusChanges.AddRange(seed.Items.Zip(items)
                .Where(pair => pair.First.Status != pair.First.InitialStatus)
                .Select(pair => new StatusChangeRow
                {
                    ItemId = pair.Second.Id,
                    Version = 1,
                    FromStatus = pair.First.InitialStatus,
                    ToStatus = pair.First.Status,
                    ChangedAtUtc = project.CreatedAtUtc,
                    ChangedById = project.CreatedById,
                }));
            db.Links.AddRange(seed.Links.Select(link => new LinkRow
            {
                PublicId = link.PublicId,
                Type = link.Type,
                FromItemId = items[link.From].Id,
                ToItemId = items[link.To].Id,
                ReviewedVersion = 1,
                CreatedAtUtc = project.CreatedAtUtc,
                CreatedById = project.CreatedById,
            }));
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }

        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<ProjectContent?> ReadAsync(int projectId, CancellationToken ct)
    {
        // Nobody can write until the end of the transaction. Otherwise there could be a link to an item that was not read.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        return await db.Projects.AnyAsync(p => p.Id == projectId, ct)
            ? new ProjectContent(
                await ItemRepository.ReadAsync(db.ActiveItems.Where(i => i.ProjectId == projectId).OrderBy(i => i.Id), ct),
                await links.ListAsync(projectId, type: null, itemId: null, ct))
            : null;
    }

    private async Task<int> AddProjectAsync(SeededProject seed, CancellationToken ct)
    {
        var row = ProjectRow.New(seed.Project);
        db.Projects.Add(row);
        await db.SaveChangesAsync(ct);
        return row.Id;
    }
}
