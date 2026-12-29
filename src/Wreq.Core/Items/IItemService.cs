using Wreq.Core.Common;

namespace Wreq.Core.Items;

public interface IItemService
{
    /// <summary>
    /// Creates an item in its type's initial status together with its links, after checking its fields and links against
    /// the project's workflow. Links the workflow requires must be given.
    /// </summary>
    Task<Result<StoredItem>> CreateAsync(string projectKey, CreateItem request, CancellationToken ct = default);

    Task<Result<StoredItem>> GetAsync(string projectKey, Guid id, CancellationToken ct = default);

    /// <summary>
    /// Replaces the item's fields (and path, when given). The current version is overwritten until it leaves the type's
    /// initial status for the first time; after that changed fields become a new version, which starts in the initial status.
    /// A conflict when the update is not based on the current revision.
    /// </summary>
    Task<Result<StoredItem>> UpdateAsync(string projectKey, Guid id, UpdateItem request, CancellationToken ct = default);

    /// <summary>Changes the status of the item's current version to any status its type declares.</summary>
    /// <param name="revision">The revision the change is based on; a conflict when it is not the current one.</param>
    Task<Result<StoredItem>> SetStatusAsync(string projectKey, Guid id, int? revision, string status, CancellationToken ct = default);

    /// <summary>The item's versions, oldest first.</summary>
    Task<Result<IReadOnlyList<ItemVersionSummary>>> ListVersionsAsync(string projectKey, Guid id, CancellationToken ct = default);

    Task<Result<ItemVersionDetails>> GetVersionAsync(string projectKey, Guid id, int version, CancellationToken ct = default);

    Task<Result<IReadOnlyList<StoredItem>>> ListAsync(string projectKey, ItemSearch search, CancellationToken ct = default);
}
