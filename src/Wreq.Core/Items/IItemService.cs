using Wreq.Core.Common;

namespace Wreq.Core.Items;

public interface IItemService
{
    /// <summary>Creates an item in its type's initial status, after checking its fields against the project's workflow.</summary>
    Task<Result<StoredItem>> CreateAsync(string projectKey, CreateItem request, CancellationToken ct = default);

    Task<Result<StoredItem>> GetAsync(string projectKey, Guid id, CancellationToken ct = default);

    /// <summary>Replaces the item's fields (and path, when given). Overwrites: there is no versioning yet.</summary>
    Task<Result<StoredItem>> UpdateAsync(string projectKey, Guid id, UpdateItem request, CancellationToken ct = default);

    Task<Result<IReadOnlyList<StoredItem>>> ListAsync(string projectKey, ItemSearch search, CancellationToken ct = default);
}
