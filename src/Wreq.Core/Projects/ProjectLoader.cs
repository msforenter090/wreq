using Wreq.Core.Workflows;

namespace Wreq.Core.Projects;

/// <summary>A project together with the workflow it is pinned to.</summary>
public sealed record LoadedProject(Project Project, WorkflowDefinition Workflow);

/// <summary>Everything about the content of a project starts with this.</summary>
public sealed class ProjectLoader(IProjectRepository projects, IWorkflowRepository workflows, WorkflowDefinitions definitions)
{
    public async Task<Result<LoadedProject>> LoadAsync(string key, CancellationToken ct)
    {
        if (await projects.FindAsync(key, ct) is not { } project)
        {
            return NotFound(key);
        }

        var stored = await workflows.FindAsync(project.Workflow.Name, project.Workflow.Version, ct);
        return new LoadedProject(project, definitions.Of(stored!));
    }

    public static Error NotFound(string key) =>
        new(ErrorKind.NotFound, "project.notFound", $"Project '{key}' does not exist.");
}
