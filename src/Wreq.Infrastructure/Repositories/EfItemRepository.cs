using Microsoft.EntityFrameworkCore;
using Wreq.Core.Items;
using Wreq.Infrastructure.Persistence;

namespace Wreq.Infrastructure.Repositories;

internal sealed class EfItemRepository(WreqDbContext db) : IItemRepository
{
    public async Task AddAsync(StoredItem item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        var projectId = await db.Projects.Where(p => p.Key == item.ProjectKey).Select(p => (int?)p.Id).SingleOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"Project '{item.ProjectKey}' does not exist.");

        db.Items.Add(new ItemRecord
        {
            PublicId = item.Id,
            ProjectId = projectId,
            Type = item.Type,
            Path = item.Path.Value,
            CurrentVersion = item.Version,
            CreatedAtUtc = item.CreatedAtUtc,
            CreatedBy = item.CreatedBy,
            UpdatedAtUtc = item.UpdatedAtUtc,
            UpdatedBy = item.UpdatedBy,
            Versions =
            [
                new ItemVersionRecord
                {
                    Version = item.Version,
                    Status = item.Status,
                    CreatedAtUtc = item.CreatedAtUtc,
                    CreatedBy = item.CreatedBy,
                    Fields = ToRecords(item),
                },
            ],
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task<StoredItem?> GetAsync(string projectKey, Guid id, CancellationToken ct = default) =>
        (await LoadAsync(db.Items.Where(i => i.PublicId == id && i.Project.Key == projectKey), ct)).SingleOrDefault();

    public async Task<bool> UpdateAsync(StoredItem item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        var record = await db.Items.SingleOrDefaultAsync(i => i.PublicId == item.Id && i.Project.Key == item.ProjectKey, ct);
        if (record is null)
        {
            return false;
        }

        // No versioning yet: overwrite the current version's field values. One SaveChanges, so one transaction.
        var old = await db.ItemFieldValues.Where(f => f.ItemId == record.Id && f.Version == record.CurrentVersion).ToListAsync(ct);
        db.ItemFieldValues.RemoveRange(old);
        foreach (var field in ToRecords(item))
        {
            field.ItemId = record.Id;
            field.Version = record.CurrentVersion;
            db.ItemFieldValues.Add(field);
        }

        record.Path = item.Path.Value;
        record.UpdatedAtUtc = item.UpdatedAtUtc;
        record.UpdatedBy = item.UpdatedBy;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<StoredItem>> ListAsync(ItemQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var items = db.Items.Where(i => i.Project.Key == query.ProjectKey && query.Types.Contains(i.Type));

        if (query.Under is { IsRoot: false } under)
        {
            // Segment-aware: ~/req matches /req and /req/..., but not /requirements.
            var path = under.Value;
            var below = path + "/";
            items = items.Where(i => i.Path == path || i.Path.StartsWith(below));
        }

        foreach (var condition in query.Conditions)
        {
            var field = condition.Field;
            var text = condition.Text;
            if (condition.Integer is { } number)
            {
                items = items.Where(i => db.ItemFieldValues.Any(f =>
                    f.ItemId == i.Id && f.Version == i.CurrentVersion && f.Field == field &&
                    (f.TextValue == text || f.IntegerValue == number)));
            }
            else
            {
                items = items.Where(i => db.ItemFieldValues.Any(f =>
                    f.ItemId == i.Id && f.Version == i.CurrentVersion && f.Field == field && f.TextValue == text));
            }
        }

        return await LoadAsync(items.OrderBy(i => i.CreatedAtUtc).ThenBy(i => i.Id), ct);
    }

    // Reads the items with the status and field values of their current version: three queries, however many items.
    private async Task<List<StoredItem>> LoadAsync(IQueryable<ItemRecord> query, CancellationToken ct)
    {
        var rows = await query.AsNoTracking()
            .Select(i => new
            {
                Item = i,
                ProjectKey = i.Project.Key,
                Status = i.Versions.Where(v => v.Version == i.CurrentVersion).Select(v => v.Status).First(),
            })
            .ToListAsync(ct);
        if (rows.Count == 0)
        {
            return [];
        }

        var ids = rows.Select(r => r.Item.Id).ToList();
        var values = await db.ItemFieldValues.AsNoTracking()
            .Where(f => ids.Contains(f.ItemId) && db.Items.Any(i => i.Id == f.ItemId && i.CurrentVersion == f.Version))
            .ToListAsync(ct);
        var byItem = values.ToLookup(f => f.ItemId);

        return [.. rows.Select(r => new StoredItem(
            r.Item.PublicId,
            r.ProjectKey,
            r.Item.Type,
            ItemPath.FromStored(r.Item.Path),
            r.Item.CurrentVersion,
            r.Status,
            byItem[r.Item.Id].ToDictionary(f => f.Field, ToValue, StringComparer.Ordinal),
            r.Item.CreatedAtUtc,
            r.Item.CreatedBy,
            r.Item.UpdatedAtUtc,
            r.Item.UpdatedBy))];
    }

    private static List<ItemFieldValueRecord> ToRecords(StoredItem item) =>
        [.. item.Fields.Select(f => new ItemFieldValueRecord
        {
            Field = f.Key,
            TextValue = f.Value.TextValue,
            IntegerValue = f.Value.IntegerValue,
            MarkdownValue = f.Value.MarkdownValue,
        })];

    private static FieldValue ToValue(ItemFieldValueRecord f) => new(f.TextValue, f.IntegerValue, f.MarkdownValue);
}
