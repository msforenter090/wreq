using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Users;
using Wreq.Infrastructure.Persistence;

namespace Wreq.Infrastructure.Repositories;

internal sealed class EfItemRepository(WreqDbContext db) : IItemRepository
{
    public async Task AddAsync(StoredItem item, IReadOnlyList<NewLink> links, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(links);
        var projectId = await db.Projects.Where(p => p.Key == item.ProjectKey).Select(p => (int?)p.Id).SingleOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"Project '{item.ProjectKey}' does not exist.");
        var users = await db.UserIdsAsync([item.CreatedBy, item.UpdatedBy, .. links.Select(l => l.CreatedBy)], ct);

        var record = new ItemRecord
        {
            PublicId = item.Id,
            ProjectId = projectId,
            Type = item.Type,
            Path = item.Path.Value,
            CurrentVersion = item.Version,
            Revision = item.Revision,
            CreatedAtUtc = item.CreatedAtUtc,
            CreatedById = users[item.CreatedBy.Id],
            UpdatedAtUtc = item.UpdatedAtUtc,
            UpdatedById = users[item.UpdatedBy.Id],
            Versions =
            [
                new ItemVersionRecord
                {
                    Version = item.Version,
                    Status = item.Status,
                    LeftInitialStatus = item.LeftInitialStatus,
                    CreatedAtUtc = item.CreatedAtUtc,
                    CreatedById = users[item.CreatedBy.Id],
                    Fields = ToRecords(item),
                },
            ],
        };
        db.Items.Add(record);

        if (links.Count > 0)
        {
            var targets = links.Select(l => l.To).Distinct().ToList();
            var ids = await db.Items.Where(i => i.ProjectId == projectId && targets.Contains(i.PublicId))
                .ToDictionaryAsync(i => i.PublicId, i => i.Id, ct);
            db.Links.AddRange(links.Select(l => new LinkRecord
            {
                PublicId = l.Id,
                ProjectId = projectId,
                Type = l.Type,
                FromItem = record,
                ToItemId = ids[l.To],
                ReviewedToVersion = l.ReviewedToVersion,
                CreatedAtUtc = l.CreatedAtUtc,
                CreatedById = users[l.CreatedBy.Id],
            }));
        }

        await db.SaveChangesAsync(ct); // one SaveChanges, so the item and its links are stored together or not at all
    }

    public async Task<IReadOnlyList<LinkEnd>> GetLinkEndsAsync(string projectKey, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        await db.Items.Where(i => i.Project.Key == projectKey && ids.Contains(i.PublicId))
            .Select(i => new LinkEnd(i.PublicId, i.Type, i.CurrentVersion))
            .ToListAsync(ct);

    public async Task<StoredItem?> GetAsync(string projectKey, Guid id, CancellationToken ct = default) =>
        (await LoadAsync(db.Items.Where(i => i.PublicId == id && i.Project.Key == projectKey), ct)).SingleOrDefault();

    public async Task<bool> UpdateAsync(StoredItem item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        await using var transaction = await BeginAsync(ct);
        if (await FindCurrentAsync(item, ct) is not var (record, version))
        {
            return false;
        }

        await db.Entry(version).Collection(v => v.Fields).LoadAsync(ct);
        db.ItemFieldValues.RemoveRange(version.Fields.ToList());
        AddFields(record.Id, item);
        await StampAsync(record, item, ct);
        await SaveAsync(transaction, ct);
        return true;
    }

    public async Task<bool> AddVersionAsync(StoredItem item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        await using var transaction = await BeginAsync(ct);
        if (await FindCurrentAsync(item, ct) is not var (record, _))
        {
            return false;
        }

        await StampAsync(record, item, ct);
        record.CurrentVersion = item.Version;
        db.ItemVersions.Add(new ItemVersionRecord
        {
            ItemId = record.Id,
            Version = item.Version,
            Status = item.Status,
            LeftInitialStatus = item.LeftInitialStatus,
            CreatedAtUtc = item.UpdatedAtUtc,
            CreatedById = record.UpdatedById,
        });
        AddFields(record.Id, item);
        await SaveAsync(transaction, ct);
        return true;
    }

    public async Task<bool> SetStatusAsync(StoredItem item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        await using var transaction = await BeginAsync(ct);
        if (await FindCurrentAsync(item, ct) is not var (record, version))
        {
            return false;
        }

        version.Status = item.Status;
        version.LeftInitialStatus = item.LeftInitialStatus;
        await StampAsync(record, item, ct);
        await SaveAsync(transaction, ct);
        return true;
    }

    public async Task<IReadOnlyList<ItemVersionSummary>> ListVersionsAsync(string projectKey, Guid id, CancellationToken ct = default) =>
        await Versions(projectKey, id)
            .OrderBy(v => v.Version)
            .Select(v => new ItemVersionSummary(v.Version, v.Status, v.CreatedAtUtc, new UserReference(v.CreatedBy.PublicId, v.CreatedBy.Name)))
            .ToListAsync(ct);

    public async Task<ItemVersionDetails?> GetVersionAsync(string projectKey, Guid id, int version, CancellationToken ct = default)
    {
        var record = await Versions(projectKey, id).Include(v => v.Fields).Include(v => v.CreatedBy)
            .SingleOrDefaultAsync(v => v.Version == version, ct);
        return record is null
            ? null
            : new ItemVersionDetails(
                record.Version,
                record.Status,
                record.Fields.ToDictionary(f => f.Field, ToValue, StringComparer.Ordinal),
                record.CreatedAtUtc,
                new UserReference(record.CreatedBy.PublicId, record.CreatedBy.Name));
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

        if (query.Status is { } status)
        {
            items = items.Where(i => i.Versions.Any(v => v.Version == i.CurrentVersion && v.Status == status));
        }

        if (query.Ids is { } ids)
        {
            items = items.Where(i => ids.Contains(i.PublicId));
        }

        foreach (var word in query.Words ?? [])
        {
            // A regular expression, because LIKE and lower() in SQLite only know the letters A-Z: they would not find Übersicht for übersicht.
            var pattern = "(?i)" + Regex.Escape(word);
            items = items.Where(i => db.ItemFieldValues.Any(f =>
                f.ItemId == i.Id && f.Version == i.CurrentVersion &&
                (Regex.IsMatch(f.TextValue!, pattern) || Regex.IsMatch(f.MarkdownValue!, pattern))));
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

    private IQueryable<ItemVersionRecord> Versions(string projectKey, Guid id) =>
        db.Items.AsNoTracking().Where(i => i.PublicId == id && i.Project.Key == projectKey).SelectMany(i => i.Versions);

    // SQLite takes the write lock when the transaction starts, so nothing can change between the check and the write.
    // Null when the caller already has a transaction, as the seed command does.
    private async Task<IDbContextTransaction?> BeginAsync(CancellationToken ct) =>
        db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;

    private async Task SaveAsync(IDbContextTransaction? transaction, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }
    }

    // The item and its current version, or null unless the item is still at the revision before the one to store.
    private async Task<(ItemRecord Item, ItemVersionRecord Version)?> FindCurrentAsync(StoredItem item, CancellationToken ct)
    {
        var record = await db.Items.SingleOrDefaultAsync(
            i => i.PublicId == item.Id && i.Project.Key == item.ProjectKey && i.Revision == item.Revision - 1, ct);
        return record is null
            ? null
            : (record, await db.ItemVersions.SingleAsync(v => v.ItemId == record.Id && v.Version == record.CurrentVersion, ct));
    }

    private void AddFields(int itemId, StoredItem item)
    {
        foreach (var field in ToRecords(item))
        {
            field.ItemId = itemId;
            field.Version = item.Version;
            db.ItemFieldValues.Add(field);
        }
    }

    private async Task StampAsync(ItemRecord record, StoredItem item, CancellationToken ct)
    {
        record.Revision = item.Revision;
        record.Path = item.Path.Value;
        record.UpdatedAtUtc = item.UpdatedAtUtc;
        record.UpdatedById = await db.UserIdAsync(item.UpdatedBy, ct);
    }

    // Reads the items with the status and field values of their current version: three queries, however many items.
    private async Task<List<StoredItem>> LoadAsync(IQueryable<ItemRecord> query, CancellationToken ct)
    {
        var rows = await query.AsNoTracking()
            .Select(i => new
            {
                Item = i,
                ProjectKey = i.Project.Key,
                CreatedBy = new UserReference(i.CreatedBy.PublicId, i.CreatedBy.Name),
                UpdatedBy = new UserReference(i.UpdatedBy.PublicId, i.UpdatedBy.Name),
                Current = i.Versions.Where(v => v.Version == i.CurrentVersion).Select(v => new { v.Status, v.LeftInitialStatus }).First(),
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
            r.Item.Revision,
            r.Current.Status,
            byItem[r.Item.Id].ToDictionary(f => f.Field, ToValue, StringComparer.Ordinal),
            r.Item.CreatedAtUtc,
            r.CreatedBy,
            r.Item.UpdatedAtUtc,
            r.UpdatedBy,
            r.Current.LeftInitialStatus))];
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
