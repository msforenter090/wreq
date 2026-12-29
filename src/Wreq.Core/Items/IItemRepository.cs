using Wreq.Core.Links;

namespace Wreq.Core.Items;

/// <summary>
/// Data provider for items and their field values. The writes that change an item store its new
/// <see cref="StoredItem.Revision"/>, and return false with nothing written unless the stored item is still at the
/// revision before it.
/// </summary>
public interface IItemRepository
{
    /// <summary>
    /// Stores a new item with its version and field values, and the links that start at it: all or nothing.
    /// The project and the items the links point to must exist.
    /// </summary>
    Task AddAsync(StoredItem item, IReadOnlyList<NewLink> links, CancellationToken ct = default);

    /// <summary>The type and current version of those of the given items that exist in the project, in any order.</summary>
    Task<IReadOnlyList<LinkEnd>> GetLinkEndsAsync(string projectKey, IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    Task<StoredItem?> GetAsync(string projectKey, Guid id, CancellationToken ct = default);

    /// <summary>Overwrites the item's path, update stamp and the field values of its current version (no new version).</summary>
    Task<bool> UpdateAsync(StoredItem item, CancellationToken ct = default);

    /// <summary>
    /// Stores the item's status and field values as a new current version, created at the item's update stamp, and
    /// updates its path. Earlier versions are not touched.
    /// </summary>
    Task<bool> AddVersionAsync(StoredItem item, CancellationToken ct = default);

    /// <summary>
    /// Sets the status of the item's current version and whether it has left its initial status, and the item's update stamp.
    /// </summary>
    Task<bool> SetStatusAsync(StoredItem item, CancellationToken ct = default);

    /// <summary>The item's versions, oldest first; empty when the item does not exist.</summary>
    Task<IReadOnlyList<ItemVersionSummary>> ListVersionsAsync(string projectKey, Guid id, CancellationToken ct = default);

    Task<ItemVersionDetails?> GetVersionAsync(string projectKey, Guid id, int version, CancellationToken ct = default);

    /// <summary>The items that match every condition of the query, oldest first.</summary>
    Task<IReadOnlyList<StoredItem>> ListAsync(ItemQuery query, CancellationToken ct = default);
}
