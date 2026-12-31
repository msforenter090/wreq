using Wreq.Core.Users;

namespace Wreq.Infrastructure.Workflows;

/// <summary>A version of a workflow. Rows are only added, never changed or deleted.</summary>
public sealed class WorkflowRow
{
    public int Id { get; init; }

    public required string Name { get; init; }

    public required int Version { get; init; }

    public required string File { get; init; }

    public required DateTime CreatedAtUtc { get; init; }

    public required int CreatedById { get; init; }

    public User CreatedBy { get; init; } = null!;
}
