namespace Wreq.Core.Links;

/// <summary>Only knows links that were not removed. The others are kept, but nothing reads them yet.</summary>
public interface ILinkRepository
{
    /// <summary>The links of a project, oldest first.</summary>
    /// <param name="type">Only links of this type. Null for all.</param>
    /// <param name="itemId">Only links that start or end at this item. Null for all.</param>
    Task<IReadOnlyList<Link>> ListAsync(int projectId, string? type, int? itemId, CancellationToken ct);

    Task<Link?> FindAsync(int projectId, Guid publicId, CancellationToken ct);

    /// <summary>Those of the items that exist in the project, in any order.</summary>
    Task<IReadOnlyList<LinkEnd>> FindEndsAsync(int projectId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct);

    Task<LinkAddition> AddAsync(NewLink link, CancellationToken ct);

    Task<LinkRemoval> RemoveAsync(RemovedLink link, CancellationToken ct);

    /// <returns>False when the target or the link has changed since they were read. Then nothing is stored.</returns>
    Task<bool> ReviewAsync(ReviewedLink link, CancellationToken ct);
}

public sealed record NewLink(
    Guid PublicId, string Type, int FromItemId, int ToItemId, int ReviewedVersion, DateTime CreatedAtUtc, int CreatedById);

/// <summary>A link of an item that is not stored yet.</summary>
public sealed record NewItemLink(Guid PublicId, string Type, int ToItemId, int ReviewedVersion);

/// <param name="Id">Null when the link was not stored.</param>
/// <param name="Exists">There is such a link already. When nothing was stored and this is false, the items are gone.</param>
public sealed record LinkAddition(int? Id, bool Exists);

/// <param name="IsRequired">The item it starts at needs a link of this type, so another one has to stay.</param>
public sealed record RemovedLink(int LinkId, bool IsRequired, DateTime RemovedAtUtc, int RemovedById);

public enum LinkRemoval
{
    Removed,
    NotFound,
    IsLastRequired,
}

/// <param name="TargetRevision">The revision of the target when it was checked. The review only counts for that.</param>
public sealed record ReviewedLink(
    int LinkId, int TargetItemId, int TargetRevision, int Version, DateTime ReviewedAtUtc, int ReviewedById);
