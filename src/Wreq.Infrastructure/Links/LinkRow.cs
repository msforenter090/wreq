using Wreq.Core.Users;
using Wreq.Infrastructure.Items;

namespace Wreq.Infrastructure.Links;

/// <summary>A link, also after it was removed. Whether it is suspect follows from the versions, so it is not stored.</summary>
public sealed class LinkRow
{
    public int Id { get; init; }

    public required Guid PublicId { get; init; }

    public required string Type { get; init; }

    public int FromItemId { get; init; }

    public ItemRow From { get; init; } = null!;

    public required int ToItemId { get; init; }

    public ItemRow To { get; init; } = null!;

    public required int ReviewedVersion { get; init; }

    public required DateTime CreatedAtUtc { get; init; }

    public required int CreatedById { get; init; }

    public User CreatedBy { get; init; } = null!;

    public DateTime? ReviewedAtUtc { get; init; }

    public int? ReviewedById { get; init; }

    public User? ReviewedBy { get; init; }

    public DateTime? RemovedAtUtc { get; init; }

    public int? RemovedById { get; init; }
}
