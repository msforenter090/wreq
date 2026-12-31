using Wreq.Core.Workflows;

namespace Wreq.Core.Projects;

/// <summary>The rules for a new project, in whatever way it is created.</summary>
public sealed class NewProjectCheck(IWorkflowRepository workflows)
{
    /// <param name="workflowVersion">Null for the latest one.</param>
    /// <returns>The workflow that the project gets. Null, with a problem, when it is not stored.</returns>
    public async Task<WorkflowFile?> ReadAsync(
        string? key, string? name, string? workflowName, int? workflowVersion, Problems problems, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            problems.Add("key", "Required.");
        }
        else if (!Project.IsKey(key))
        {
            problems.Add("key", "2 to 10 uppercase letters or digits, starting with a letter.");
        }

        problems.CheckLine("name", name, Project.MaxNameLength);
        return await FindWorkflowAsync(workflowName, workflowVersion, problems, ct);
    }

    private async Task<WorkflowFile?> FindWorkflowAsync(string? name, int? version, Problems problems, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            problems.Add("workflow.name", "Required.");
            return null;
        }

        if (await workflows.FindAsync(name, version, ct) is { } found)
        {
            return found;
        }

        if (version is not null && await workflows.FindAsync(name, null, ct) is { } latest)
        {
            problems.Add("workflow.version", $"The workflow '{name}' has the versions 1 to {latest.Workflow.Version}.");
        }
        else
        {
            problems.Add("workflow.name", $"There is no workflow '{name}'. Upload it first.");
        }

        return null;
    }
}
