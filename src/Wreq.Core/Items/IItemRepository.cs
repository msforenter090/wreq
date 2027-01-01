using Wreq.Core.Links;

namespace Wreq.Core.Items;

/// <summary>Only knows items that were not removed. The others are kept, but nothing reads them yet.</summary>
public interface IItemRepository
{
    /// <summary>The items whose current version fits, ordered by type and number.</summary>
    Task<IReadOnlyList<Item>> SearchAsync(int projectId, ItemFilter filter, CancellationToken ct);

    Task<Item?> FindAsync(int projectId, Guid publicId, CancellationToken ct);

    Task<Item?> FindByNumberAsync(int projectId, ItemNumber number, CancellationToken ct);

    /// <summary>Those of the items that exist in the project, ordered by type and number.</summary>
    Task<IReadOnlyList<Item>> ListAsync(int projectId, IReadOnlyCollection<int> itemIds, CancellationToken ct);

    /// <summary>The paths that have items, in alphabetical order.</summary>
    Task<IReadOnlyList<PathCount>> CountByPathAsync(int projectId, CancellationToken ct);

    /// <summary>Whether the project has items, or had some that were removed. Their numbers are taken too.</summary>
    Task<bool> HasAnyAsync(int projectId, CancellationToken ct);

    /// <summary>Stores a new item with its first version and its links, and gives it the next number of its type.</summary>
    /// <returns>Null when the project or an item at the end of a link does not exist any more. Then nothing is stored.</returns>
    Task<StoredItem?> AddAsync(NewItem item, CancellationToken ct);

    /// <returns>False when the item is not at this revision any more. Then nothing is stored.</returns>
    Task<bool> UpdateAsync(ItemUpdate update, CancellationToken ct);

    /// <summary>Changes the status of the current version, and adds the change to the history.</summary>
    /// <returns>False when the item is not at this revision any more. Then nothing is stored.</returns>
    Task<bool> ChangeStatusAsync(ItemStatusUpdate update, CancellationToken ct);

    /// <summary>Starts the next version of the item as a draft, with the same fields as the current one.</summary>
    /// <returns>False when the item is not at this revision any more. Then nothing is stored.</returns>
    Task<bool> StartVersionAsync(NewItemVersion version, CancellationToken ct);

    /// <summary>Marks the item and all its links as removed.</summary>
    Task<ItemRemoval> RemoveAsync(RemovedItem item, CancellationToken ct);

    /// <summary>All versions, oldest first.</summary>
    Task<IReadOnlyList<ItemVersion>> ListVersionsAsync(int itemId, CancellationToken ct);

    Task<(ItemVersion Version, IReadOnlyDictionary<string, FieldValue> Fields)?> FindVersionAsync(
        int itemId, int version, CancellationToken ct);

    /// <summary>All changes of the status, oldest first.</summary>
    Task<IReadOnlyList<StatusChange>> ListStatusChangesAsync(int itemId, CancellationToken ct);
}

public sealed record NewItem(
    int ProjectId,
    Guid PublicId,
    string Type,
    string Path,
    string Status,
    IReadOnlyDictionary<string, FieldValue> Fields,
    IReadOnlyList<NewItemLink> Links,
    DateTime CreatedAtUtc,
    int CreatedById);

/// <summary>What the database decides about a new item.</summary>
public sealed record StoredItem(int Id, int Number);

/// <param name="Revision">The revision that the update is based on.</param>
/// <param name="Version">The current version, which stays the same.</param>
/// <param name="Fields">All fields of the version. Null when they stay as they are.</param>
public sealed record ItemUpdate(
    int ItemId,
    int Revision,
    string Path,
    int Version,
    IReadOnlyDictionary<string, FieldValue>? Fields,
    DateTime UpdatedAtUtc,
    int UpdatedById);

/// <param name="Revision">The revision that the change is based on.</param>
public sealed record ItemStatusUpdate(
    int ItemId, int Revision, int Version, string From, string To, DateTime ChangedAtUtc, int ChangedById);

/// <param name="Revision">The revision that the new version is based on.</param>
/// <param name="Version">The number of the new version.</param>
public sealed record NewItemVersion(
    int ItemId,
    int Revision,
    int Version,
    IReadOnlyDictionary<string, FieldValue> Fields,
    DateTime CreatedAtUtc,
    int CreatedById);

/// <param name="Revision">The revision that the removal is based on.</param>
/// <param name="RequiredLinkTypes">Link types of which an item at the start always needs one, and that can lead to this item.</param>
public sealed record RemovedItem(
    int ItemId, int Revision, IReadOnlyList<string> RequiredLinkTypes, DateTime RemovedAtUtc, int RemovedById);

/// <param name="IsRemoved">When this is false, nothing was stored.</param>
/// <param name="NeededBy">
/// The items that would lose their last link of a required type, ordered by type and number. When nothing was stored and there are
/// none, the item is not at this revision any more.
/// </param>
public sealed record ItemRemoval(bool IsRemoved, IReadOnlyList<ItemNumber> NeededBy);

/// <summary>What to search for. Everything has to hold.</summary>
/// <param name="Types">The names of the types that can match.</param>
/// <param name="Path">Items at this path and below it. Null for all.</param>
public sealed record ItemFilter(
    IReadOnlyList<string> Types,
    string? Path,
    string? Status,
    IReadOnlyList<SearchWord> Words,
    IReadOnlyList<FieldCondition> Fields);

/// <summary>A word that has to be in the title or a Markdown field, or that is the number of the item.</summary>
public sealed record SearchWord(string Text, ItemNumber? Number);

public sealed record ItemNumber(string Type, int Number);

/// <summary>The whole value of a field. It is compared as a text, and as a number too when it is one.</summary>
public sealed record FieldCondition(string Field, string Text, long? Number);
