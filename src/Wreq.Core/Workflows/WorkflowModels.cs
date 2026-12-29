namespace Wreq.Core.Workflows;

/// <summary>One stored version of a workflow file, as the data provider returns it.</summary>
public sealed record StoredWorkflow(string Name, int Version, string Yaml, string Hash, DateTime CreatedAtUtc);

public sealed record WorkflowSummary(string Name, int Version, string Hash, DateTime CreatedAtUtc)
{
    public static WorkflowSummary From(StoredWorkflow w) => new(w.Name, w.Version, w.Hash, w.CreatedAtUtc);
}

public sealed record WorkflowDetails(WorkflowSummary Summary, string Yaml, WorkflowDefinition Definition);

/// <param name="Created">False when the uploaded file was identical to the latest version, which is then returned.</param>
public sealed record UploadedWorkflow(WorkflowSummary Workflow, bool Created);
