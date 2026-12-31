using Microsoft.EntityFrameworkCore;
using Wreq.Core.Items;
using Wreq.Core.Users;
using Wreq.Core.Workflows;
using Wreq.Infrastructure.Links;

namespace Wreq.Infrastructure.Items;

public sealed class ItemRepository(WreqDbContext db) : IItemRepository
{
    public async Task<IReadOnlyList<Item>> SearchAsync(int projectId, ItemFilter filter, CancellationToken ct)
    {
        var items = db.Items.Where(i => i.ProjectId == projectId && filter.Types.Contains(i.Type));

        if (filter.Path is { } path)
        {
            // Everything below starts with "<path>/", and '0' is the character after '/'.
            var (from, to) = (path + "/", path + "0");
            items = items.Where(i =>
                i.Path == path || (string.Compare(i.Path, from) >= 0 && string.Compare(i.Path, to) < 0));
        }

        if (filter.Status is { } status)
        {
            items = items.Where(i => i.Versions.Any(v => v.Version == i.CurrentVersion && v.Status == status));
        }

        foreach (var (field, text, number) in filter.Fields)
        {
            var values = db.ItemFieldValues.Where(f => f.Field == field && f.TextValue == text);
            if (number is { } whole)
            {
                values = db.ItemFieldValues.Where(f => f.Field == field && (f.TextValue == text || f.IntegerValue == whole));
            }

            items = items.Where(i => values.Any(f => f.ItemId == i.Id && f.Version == i.CurrentVersion));
        }

        foreach (var word in filter.Words)
        {
            var (type, number) = (word.Number?.Type, word.Number?.Number);
            items = items.Where(i =>
                (i.Type == type && i.Number == number)
                || db.ItemFieldValues.Any(f =>
                    f.ItemId == i.Id
                    && f.Version == i.CurrentVersion
                    && (f.Field == ItemType.TitleField || f.MarkdownValue != null)
                    && TextSearch.Contains(f.TextValue ?? f.MarkdownValue, word.Text)));
        }

        return await ReadAsync(items.OrderBy(i => i.Type).ThenBy(i => i.Number), ct);
    }

    public async Task<Item?> FindAsync(int projectId, Guid publicId, CancellationToken ct) =>
        (await ReadAsync(db.Items.Where(i => i.ProjectId == projectId && i.PublicId == publicId), ct)).SingleOrDefault();

    public async Task<Item?> FindByNumberAsync(int projectId, ItemNumber number, CancellationToken ct) =>
        (await ReadAsync(
            db.Items.Where(i => i.ProjectId == projectId && i.Type == number.Type && i.Number == number.Number), ct)).SingleOrDefault();

    public Task<IReadOnlyList<Item>> ListAsync(int projectId, IReadOnlyCollection<int> itemIds, CancellationToken ct) => ReadAsync(

        // As one parameter, because there can be more of them than a statement can have.
        db.Items
            .Where(i => i.ProjectId == projectId && EF.Parameter(itemIds).Contains(i.Id))
            .OrderBy(i => i.Type)
            .ThenBy(i => i.Number),
        ct);

    public async Task<IReadOnlyList<PathCount>> CountByPathAsync(int projectId, CancellationToken ct) => await db.Items
        .Where(i => i.ProjectId == projectId)
        .GroupBy(i => i.Path)
        .OrderBy(group => group.Key)
        .Select(group => new PathCount(group.Key, group.Count()))
        .ToListAsync(ct);

    public Task<bool> HasAnyAsync(int projectId, CancellationToken ct) => db.Items.AnyAsync(i => i.ProjectId == projectId, ct);

    public async Task<StoredItem?> AddAsync(NewItem item, CancellationToken ct)
    {
        // The transaction has the write lock from its start. So the project stays, and nobody else takes the number.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!await db.Projects.AnyAsync(p => p.Id == item.ProjectId, ct))
        {
            return null;
        }

        var highest = await db.Items
            .Where(i => i.ProjectId == item.ProjectId && i.Type == item.Type)
            .MaxAsync(i => (int?)i.Number, ct) ?? 0;
        var row = ItemRow.New(
            item.ProjectId,
            item.PublicId,
            item.Type,
            highest + 1,
            item.Path,
            item.Status,
            isOpen: true,
            item.Fields,
            item.CreatedAtUtc,
            item.CreatedById);
        db.Items.Add(row);
        db.Links.AddRange(item.Links.Select(link => new LinkRow
        {
            PublicId = link.PublicId,
            Type = link.Type,
            From = row,
            ToItemId = link.ToItemId,
            ReviewedVersion = link.ReviewedVersion,
            CreatedAtUtc = item.CreatedAtUtc,
            CreatedById = item.CreatedById,
        }));
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        await transaction.CommitAsync(ct);
        return new StoredItem(row.Id, row.Number);
    }

    public async Task<bool> UpdateAsync(ItemUpdate update, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var changed = await db.Items
            .Where(i => i.Id == update.ItemId && i.Revision == update.Revision)
            .ExecuteUpdateAsync(
                item => item
                    .SetProperty(i => i.Revision, update.Revision + 1)
                    .SetProperty(i => i.Path, update.Path)
                    .SetProperty(i => i.CurrentVersion, update.Version)
                    .SetProperty(i => i.UpdatedAtUtc, update.UpdatedAtUtc)
                    .SetProperty(i => i.UpdatedById, update.UpdatedById),
                ct);
        if (changed == 0)
        {
            return false;
        }

        if (update.NewVersionStatus is { } status)
        {
            db.ItemVersions.Add(new ItemVersionRow
            {
                ItemId = update.ItemId,
                Version = update.Version,
                Status = status,
                IsOpen = true,
                CreatedAtUtc = update.UpdatedAtUtc,
                CreatedById = update.UpdatedById,
            });
        }

        if (update.Fields is { } fields)
        {
            // There are none yet when the version is new.
            await db.ItemFieldValues
                .Where(f => f.ItemId == update.ItemId && f.Version == update.Version)
                .ExecuteDeleteAsync(ct);
            db.ItemFieldValues.AddRange(fields.Select(field => ItemFieldValueRow.New(update.ItemId, update.Version, field.Key, field.Value)));
        }

        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<bool> ChangeStatusAsync(ItemStatusUpdate update, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var changed = await db.Items
            .Where(i => i.Id == update.ItemId && i.Revision == update.Revision)
            .ExecuteUpdateAsync(
                item => item
                    .SetProperty(i => i.Revision, update.Revision + 1)
                    .SetProperty(i => i.UpdatedAtUtc, update.ChangedAtUtc)
                    .SetProperty(i => i.UpdatedById, update.ChangedById),
                ct);
        if (changed == 0)
        {
            return false;
        }

        await db.ItemVersions
            .Where(v => v.ItemId == update.ItemId && v.Version == update.Version)
            .ExecuteUpdateAsync(
                version => version.SetProperty(v => v.Status, update.To).SetProperty(v => v.IsOpen, false), ct);
        db.StatusChanges.Add(new StatusChangeRow
        {
            ItemId = update.ItemId,
            Version = update.Version,
            FromStatus = update.From,
            ToStatus = update.To,
            ChangedAtUtc = update.ChangedAtUtc,
            ChangedById = update.ChangedById,
        });
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<ItemVersion>> ListVersionsAsync(int itemId, CancellationToken ct) => await db.ItemVersions
        .Where(v => v.ItemId == itemId)
        .OrderBy(v => v.Version)
        .Select(v => new ItemVersion(
            v.Version, v.Status, v.IsOpen, v.CreatedAtUtc, new UserRef(v.CreatedBy.PublicId, v.CreatedBy.Name)))
        .ToListAsync(ct);

    public async Task<(ItemVersion Version, IReadOnlyDictionary<string, FieldValue> Fields)?> FindVersionAsync(
        int itemId, int version, CancellationToken ct)
    {
        var found = await db.ItemVersions
            .Where(v => v.ItemId == itemId && v.Version == version)
            .Select(v => new
            {
                Version = new ItemVersion(
                    v.Version, v.Status, v.IsOpen, v.CreatedAtUtc, new UserRef(v.CreatedBy.PublicId, v.CreatedBy.Name)),
                v.Fields,
            })
            .AsNoTracking()
            .SingleOrDefaultAsync(ct);
        return found is null ? null : (found.Version, ToValues(found.Fields));
    }

    public async Task<IReadOnlyList<StatusChange>> ListStatusChangesAsync(int itemId, CancellationToken ct) => await db.StatusChanges
        .Where(c => c.ItemId == itemId)
        .OrderBy(c => c.Id)
        .Select(c => new StatusChange(
            c.Version, c.FromStatus, c.ToStatus, c.ChangedAtUtc, new UserRef(c.ChangedBy.PublicId, c.ChangedBy.Name)))
        .ToListAsync(ct);

    /// <summary>
    /// Reads items with everything about their current version in one statement. With several, a change in between could give the
    /// revision of one state and the fields of another.
    /// </summary>
    internal static async Task<IReadOnlyList<Item>> ReadAsync(IQueryable<ItemRow> items, CancellationToken ct)
    {
        var rows = await items
            .Select(i => new
            {
                Item = i,
                CreatedBy = new UserRef(i.CreatedBy.PublicId, i.CreatedBy.Name),
                UpdatedBy = new UserRef(i.UpdatedBy.PublicId, i.UpdatedBy.Name),
                Current = i.Versions
                    .Where(v => v.Version == i.CurrentVersion)
                    .Select(v => new
                    {
                        Version = new ItemVersion(
                            v.Version, v.Status, v.IsOpen, v.CreatedAtUtc, new UserRef(v.CreatedBy.PublicId, v.CreatedBy.Name)),
                        v.Fields,
                    })
                    .Single(),
            })
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
        return
        [
            .. rows.Select(row => new Item(
                row.Item.Id,
                row.Item.PublicId,
                row.Item.Type,
                row.Item.Number,
                row.Item.Path,
                row.Item.Revision,
                row.Current.Version,
                ToValues(row.Current.Fields),
                row.Item.CreatedAtUtc,
                row.CreatedBy,
                row.Item.UpdatedAtUtc,
                row.UpdatedBy)),
        ];
    }

    private static Dictionary<string, FieldValue> ToValues(IEnumerable<ItemFieldValueRow> rows) => rows.ToDictionary(
        row => row.Field,
        row => row switch
        {
            { TextValue: { } text } => new TextValue(text),
            { IntegerValue: { } number } => new IntegerValue(number),
            { MarkdownValue: { } text } => (FieldValue)new MarkdownValue(text),
            _ => throw new InvalidOperationException($"The field '{row.Field}' has a row without a value."),
        });
}
