namespace Wreq.Infrastructure.Persistence;

/// <summary>One stored version of a workflow file. Rows are never updated after insert.</summary>
public sealed class WorkflowRecord
{
    public int Id { get; set; }

    public required string Name { get; set; }

    public int Version { get; set; }

    public required string Yaml { get; set; }

    public required string Hash { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
