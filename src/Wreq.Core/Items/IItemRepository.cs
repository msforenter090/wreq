using Wreq.Core.Links;

namespace Wreq.Core.Items;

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

    Task<bool> HasAnyAsync(int projectId, CancellationToken ct);

    /// <summary>Stores a new item with its first version and its links, and gives it the next number of its type.</summary>
    /// <returns>Null when the project does not exist any more.</returns>
    Task<StoredItem?> AddAsync(NewItem item, CancellationToken ct);

    /// <returns>False when the item is not at this revision any more. Then nothing is stored.</returns>
    Task<bool> UpdateAsync(ItemUpdate update, CancellationToken ct);

    /// <summary>Changes the status of the current version, and adds the change to the history.</summary>
    /// <returns>False when the item is not at this revision any more. Then nothing is stored.</returns>
    Task<bool> ChangeStatusAsync(ItemStatusUpdate update, CancellationToken ct);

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
/// <param name="Version">The version that is current afterwards.</param>
/// <param name="NewVersionStatus">The status of the new version. Null when no version is started.</param>
/// <param name="Fields">All fields of the version. Null when they stay as they are.</param>
public sealed record ItemUpdate(
    int ItemId,
    int Revision,
    string Path,
    int Version,
    string? NewVersionStatus,
    IReadOnlyDictionary<string, FieldValue>? Fields,
    DateTime UpdatedAtUtc,
    int UpdatedById);

/// <param name="Revision">The revision that the change is based on.</param>
public sealed record ItemStatusUpdate(
    int ItemId, int Revision, int Version, string From, string To, DateTime ChangedAtUtc, int ChangedById);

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
