using Wreq.Core.Users;

namespace Wreq.Infrastructure.Items;

public sealed class ItemRow
{
    public int Id { get; init; }

    public required Guid PublicId { get; init; }

    public required int ProjectId { get; init; }

    public required string Type { get; init; }

    public required int Number { get; init; }

    public required string Path { get; init; }

    public required int CurrentVersion { get; init; }

    public required int Revision { get; init; }

    public required DateTime CreatedAtUtc { get; init; }

    public required int CreatedById { get; init; }

    public User CreatedBy { get; init; } = null!;

    public required DateTime UpdatedAtUtc { get; init; }

    public required int UpdatedById { get; init; }

    public User UpdatedBy { get; init; } = null!;

    public List<ItemVersionRow> Versions { get; init; } = [];
}

/// <summary>A version stays as it is once it is no longer open. Only its status can still change.</summary>
public sealed class ItemVersionRow
{
    public int ItemId { get; init; }

    public required int Version { get; init; }

    public required string Status { get; init; }

    public required bool IsOpen { get; init; }

    public required DateTime CreatedAtUtc { get; init; }

    public required int CreatedById { get; init; }

    public User CreatedBy { get; init; } = null!;

    public List<ItemFieldValueRow> Fields { get; init; } = [];
}

/// <summary>One field of one version, with its value in the column for its type. An empty field has no row.</summary>
public sealed class ItemFieldValueRow
{
    public int ItemId { get; init; }

    public int Version { get; init; }

    public required string Field { get; init; }

    public string? TextValue { get; init; }

    public long? IntegerValue { get; init; }

    public string? MarkdownValue { get; init; }
}

/// <summary>Rows are only added.</summary>
public sealed class StatusChangeRow
{
    public int Id { get; init; }

    public required int ItemId { get; init; }

    public required int Version { get; init; }

    public required string FromStatus { get; init; }

    public required string ToStatus { get; init; }

    public required DateTime ChangedAtUtc { get; init; }

    public required int ChangedById { get; init; }

    public User ChangedBy { get; init; } = null!;
}
