namespace Wreq.Core.Items;

/// <summary>Data provider for items and their field values.</summary>
public interface IItemRepository
{
    /// <summary>Stores a new item with its version and field values. The project must exist.</summary>
    Task AddAsync(StoredItem item, CancellationToken ct = default);

    Task<StoredItem?> GetAsync(string projectKey, Guid id, CancellationToken ct = default);

    /// <summary>Overwrites the item's path, update stamp and the field values of its current version (no new version).</summary>
    /// <returns>False, with nothing written, unless the stored item is still at this version and in this status.</returns>
    Task<bool> UpdateAsync(StoredItem item, CancellationToken ct = default);

    /// <summary>
    /// Stores the item's status and field values as a new current version, created at the item's update stamp, and
    /// updates its path. Earlier versions are not touched.
    /// </summary>
    /// <returns>False, with nothing written, unless the stored item is still at the version before this one.</returns>
    Task<bool> AddVersionAsync(StoredItem item, CancellationToken ct = default);

    /// <summary>Sets the status of the item's current version, and the item's update stamp.</summary>
    /// <returns>False, with nothing written, unless the stored item is still at this version.</returns>
    Task<bool> SetStatusAsync(StoredItem item, CancellationToken ct = default);

    /// <summary>The item's versions, oldest first; empty when the item does not exist.</summary>
    Task<IReadOnlyList<ItemVersionSummary>> ListVersionsAsync(string projectKey, Guid id, CancellationToken ct = default);

    Task<ItemVersionDetails?> GetVersionAsync(string projectKey, Guid id, int version, CancellationToken ct = default);

    /// <summary>The items that match every condition of the query, oldest first.</summary>
    Task<IReadOnlyList<StoredItem>> ListAsync(ItemQuery query, CancellationToken ct = default);
}
