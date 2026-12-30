using System.Text.RegularExpressions;
using Wreq.Core.Common;
using Wreq.Core.Workflows;

namespace Wreq.Core.Projects;

public sealed partial class ProjectService(IProjectRepository projects, IWorkflowRepository workflows, TimeProvider clock) : IProjectService
{
    public async Task<Result<ProjectSummary>> CreateAsync(CreateProject request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = Validate(request);
        if (errors.Count > 0)
        {
            return Error.Validation("project.invalid", "The project is not valid.", errors);
        }

        var workflow = request.WorkflowVersion is { } version
            ? await workflows.GetAsync(request.WorkflowName, version, ct)
            : await workflows.GetLatestAsync(request.WorkflowName, ct);
        if (workflow is null)
        {
            var which = request.WorkflowVersion is null ? "" : $" version {request.WorkflowVersion}";
            return Error.NotFound("workflow.notFound", $"Workflow '{request.WorkflowName}'{which} does not exist.");
        }

        if (await projects.ExistsAsync(request.Key, ct))
        {
            return KeyTaken(request.Key);
        }

        var project = new StoredProject(request.Key, request.Name.Trim(), workflow.Name, workflow.Version, clock.UtcNowMilliseconds());
        if (!await projects.TryAddAsync(project, ct))
        {
            return KeyTaken(request.Key); // Created by someone else between the check and the insert.
        }

        return ProjectSummary.From(project);
    }

    public async Task<IReadOnlyList<ProjectSummary>> ListAsync(CancellationToken ct = default) =>
        [.. (await projects.ListAsync(ct)).Select(ProjectSummary.From)];

    public async Task<Result<ProjectSummary>> GetAsync(string key, CancellationToken ct = default)
    {
        var project = await projects.GetAsync(key, ct);
        return project is null ? ProjectNotFound(key) : ProjectSummary.From(project);
    }

    public async Task<Result<WorkflowDetails>> GetWorkflowAsync(string key, CancellationToken ct = default)
    {
        var project = await projects.GetAsync(key, ct);
        if (project is null)
        {
            return ProjectNotFound(key);
        }

        var workflow = await workflows.GetAsync(project.WorkflowName, project.WorkflowVersion, ct)
            ?? throw new InvalidOperationException(
                $"Project '{key}' is pinned to workflow '{project.WorkflowName}' version {project.WorkflowVersion}, which does not exist.");
        return WorkflowService.ToDetails(workflow);
    }

    public async Task<Result<IReadOnlyList<ItemTypeDefinition>>> GetItemTypesAsync(string key, ItemKind? kind, CancellationToken ct = default)
    {
        var workflow = await GetWorkflowAsync(key, ct);
        if (!workflow.IsSuccess)
        {
            return workflow.Error!;
        }

        IReadOnlyList<ItemTypeDefinition> types =
            [.. workflow.Value!.Definition.ItemTypes.Where(t => kind is null || t.Kind == kind)];
        return Result<IReadOnlyList<ItemTypeDefinition>>.Success(types);
    }

    public async Task<Result<bool>> DeleteAsync(string key, CancellationToken ct = default) =>
        await projects.DeleteAsync(key, ct) ? true : ProjectNotFound(key);

    private static List<ValidationError> Validate(CreateProject request)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(request.Key) || !KeyPattern().IsMatch(request.Key))
        {
            errors.Add(new("key", "Use 2 to 10 uppercase letters or digits, starting with a letter, e.g. 'WREQ'."));
        }

        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 200)
        {
            errors.Add(new("name", "Required, at most 200 characters."));
        }

        if (string.IsNullOrWhiteSpace(request.WorkflowName))
        {
            errors.Add(new("workflowName", "Required."));
        }

        return errors;
    }

    private static Error KeyTaken(string key) => Error.Conflict("project.keyTaken", $"A project with key '{key}' already exists.");

    private static Error ProjectNotFound(string key) => Error.NotFound("project.notFound", $"Project '{key}' does not exist.");

    [GeneratedRegex("^[A-Z][A-Z0-9]{1,9}$")]
    private static partial Regex KeyPattern();
}
