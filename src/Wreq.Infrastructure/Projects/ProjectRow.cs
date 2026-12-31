using Wreq.Core.Users;
using Wreq.Infrastructure.Workflows;

namespace Wreq.Infrastructure.Projects;

public sealed class ProjectRow
{
    public int Id { get; init; }

    public required string Key { get; init; }

    public required string Name { get; init; }

    public required int WorkflowId { get; init; }

    public WorkflowRow Workflow { get; init; } = null!;

    public required DateTime CreatedAtUtc { get; init; }

    public required int CreatedById { get; init; }

    public User CreatedBy { get; init; } = null!;
}
