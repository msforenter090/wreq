namespace Wreq.Infrastructure.Persistence;

/// <summary>An item's identity. <see cref="Id"/> is internal; <see cref="PublicId"/> is the only id that leaves the server.</summary>
public sealed class ItemRecord
{
    public int Id { get; set; }

    public Guid PublicId { get; set; }

    public int ProjectId { get; set; }

    public ProjectRecord Project { get; set; } = null!;

    public required string Type { get; set; }

    /// <summary>The virtual path, stored normalised without <c>~</c> (<c>/</c> for the root). Updated in place, not versioned.</summary>
    public required string Path { get; set; }

    /// <summary>The newest version. Its field values are only overwritten until it leaves the item type's initial status.</summary>
    public int CurrentVersion { get; set; }

    /// <summary>Starts at 1 and goes up by one on every change, so a change based on an old read can be refused.</summary>
    public int Revision { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public int CreatedById { get; set; }

    public UserRecord CreatedBy { get; set; } = null!;

    public DateTime UpdatedAtUtc { get; set; }

    public int UpdatedById { get; set; }

    public UserRecord UpdatedBy { get; set; } = null!;

    public List<ItemVersionRecord> Versions { get; set; } = [];
}

/// <summary>One version of an item. Key: (ItemId, Version).</summary>
public sealed class ItemVersionRecord
{
    public int ItemId { get; set; }

    public int Version { get; set; }

    public required string Status { get; set; }

    /// <summary>Whether the version has ever had another status than its type's initial one; its field values are then final.</summary>
    public bool LeftInitialStatus { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public int CreatedById { get; set; }

    public UserRecord CreatedBy { get; set; } = null!;

    public List<ItemFieldValueRecord> Fields { get; set; } = [];
}

/// <summary>
/// One field value of one item version. Key: (ItemId, Version, Field). Exactly one value column is set (a CHECK
/// constraint enforces it): TextValue for string and enum fields, IntegerValue for integer, MarkdownValue for markdown.
/// </summary>
public sealed class ItemFieldValueRecord
{
    public int ItemId { get; set; }

    public int Version { get; set; }

    public required string Field { get; set; }

    public string? TextValue { get; set; }

    public long? IntegerValue { get; set; }

    public string? MarkdownValue { get; set; }
}

/// <summary>A link between two items of one project. Removed links are kept, with RemovedAtUtc set.</summary>
public sealed class LinkRecord
{
    public int Id { get; set; }

    public Guid PublicId { get; set; }

    public int ProjectId { get; set; }

    public required string Type { get; set; }

    public int FromItemId { get; set; }

    public ItemRecord FromItem { get; set; } = null!;

    public int ToItemId { get; set; }

    public ItemRecord ToItem { get; set; } = null!;

    /// <summary>The target's version when the link was made or last reviewed; the link is suspect once the target is newer.</summary>
    public int ReviewedToVersion { get; set; }

    /// <summary>The last review; null when the link was never marked reviewed.</summary>
    public DateTime? ReviewedAtUtc { get; set; }

    public int? ReviewedById { get; set; }

    public UserRecord? ReviewedBy { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public int CreatedById { get; set; }

    public UserRecord CreatedBy { get; set; } = null!;

    public DateTime? RemovedAtUtc { get; set; }

    public int? RemovedById { get; set; }

    public UserRecord? RemovedBy { get; set; }
}
