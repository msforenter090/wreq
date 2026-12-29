using Wreq.Core.Common;
using Wreq.Core.Workflows;

namespace Wreq.Core.Projects;

/// <summary>A project together with the parsed workflow version it is pinned to.</summary>
public sealed record PinnedWorkflow(StoredProject Project, WorkflowDefinition Workflow)
{
    /// <summary>Reads the project and its pinned workflow version: one call to each data provider, none to workflows for an unknown project.</summary>
    internal static async Task<Result<PinnedWorkflow>> LoadAsync(
        IProjectRepository projects,
        IWorkflowRepository workflows,
        string key,
        CancellationToken ct)
    {
        var project = await projects.GetAsync(key, ct);
        if (project is null)
        {
            return Error.NotFound("project.notFound", $"Project '{key}' does not exist.");
        }

        var workflow = await workflows.GetAsync(project.WorkflowName, project.WorkflowVersion, ct)
            ?? throw new InvalidOperationException(
                $"Project '{key}' is pinned to workflow '{project.WorkflowName}' version {project.WorkflowVersion}, which does not exist.");
        return new PinnedWorkflow(project, WorkflowService.ToDetails(workflow).Definition);
    }

    /// <summary>An item type by its name (<c>requirement</c>) or its prefix (<c>REQ</c>).</summary>
    public ItemTypeDefinition? FindItemType(string nameOrPrefix) =>
        Workflow.FindItemType(nameOrPrefix) ?? Workflow.ItemTypes.FirstOrDefault(t => t.Prefix == nameOrPrefix);
}
