namespace Wreq.Core.Links;

/// <summary>Data provider for links between items. Removed links are kept (with a removal stamp) but never returned.</summary>
public interface ILinkRepository
{
    /// <returns>False when the same active link (type, from, to) already exists.</returns>
    Task<bool> TryAddAsync(NewLink link, CancellationToken ct = default);

    Task<StoredLink?> GetAsync(string projectKey, Guid id, CancellationToken ct = default);

    /// <summary>Active links, oldest first.</summary>
    /// <param name="item">Only links that start or end at this item.</param>
    /// <param name="type">Only links of this type.</param>
    Task<IReadOnlyList<StoredLink>> ListAsync(string projectKey, Guid? item, string? type, CancellationToken ct = default);

    /// <summary>Marks the link removed; it is kept for history.</summary>
    /// <param name="keepOne">Refuse to remove the last active link of its type from its item.</param>
    Task<LinkRemoval> RemoveAsync(
        string projectKey, Guid id, bool keepOne, DateTime removedAtUtc, string removedBy, CancellationToken ct = default);
}
