namespace Wreq.Core.Projects;

/// <summary>A project as the data provider stores it, pinned to one workflow version.</summary>
public sealed record StoredProject(string Key, string Name, string WorkflowName, int WorkflowVersion, DateTime CreatedAtUtc);

/// <param name="WorkflowVersion">Leave out to pin the latest version of the workflow.</param>
public sealed record CreateProject(string Key, string Name, string WorkflowName, int? WorkflowVersion);

public sealed record ProjectSummary(string Key, string Name, string WorkflowName, int WorkflowVersion, DateTime CreatedAtUtc)
{
    public static ProjectSummary From(StoredProject p) => new(p.Key, p.Name, p.WorkflowName, p.WorkflowVersion, p.CreatedAtUtc);
}
