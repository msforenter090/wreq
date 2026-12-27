namespace Wreq.Core.Items;

/// <summary>Data provider for items and their field values.</summary>
public interface IItemRepository
{
    /// <summary>Stores a new item with its version and field values. The project must exist.</summary>
    Task AddAsync(StoredItem item, CancellationToken ct = default);

    Task<StoredItem?> GetAsync(string projectKey, Guid id, CancellationToken ct = default);

    /// <summary>Overwrites the item's path, field values and update stamp (no new version).</summary>
    /// <returns>False when the item does not exist.</returns>
    Task<bool> UpdateAsync(StoredItem item, CancellationToken ct = default);

    /// <summary>The items that match every condition of the query, oldest first.</summary>
    Task<IReadOnlyList<StoredItem>> ListAsync(ItemQuery query, CancellationToken ct = default);
}
