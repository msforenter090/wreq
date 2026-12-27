namespace Wreq.Infrastructure.Persistence;

public sealed class ProjectRecord
{
    public int Id { get; set; }

    public required string Key { get; set; }

    public required string Name { get; set; }

    /// <summary>The exact workflow version the project was created with. It never changes.</summary>
    public int WorkflowId { get; set; }

    public WorkflowRecord Workflow { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; }
}
