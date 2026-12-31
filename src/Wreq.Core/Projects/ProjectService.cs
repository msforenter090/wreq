using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Core.Projects;

public interface IProjectService
{
    Task<IReadOnlyList<Project>> ListAsync(CancellationToken ct);

    Task<Result<Project>> GetAsync(string key, CancellationToken ct);

    /// <param name="workflowVersion">Null for the latest one.</param>
    Task<Result<Project>> CreateAsync(
        string? key, string? name, string? workflowName, int? workflowVersion, User author, CancellationToken ct);

    Task<Result> DeleteAsync(string key, CancellationToken ct);

    Task<Result<DefinedWorkflow>> GetWorkflowAsync(string key, CancellationToken ct);

    /// <param name="kind"><c>item</c>, <c>document</c>, or null for both.</param>
    Task<Result<IReadOnlyList<ItemType>>> ListItemTypesAsync(string key, string? kind, CancellationToken ct);
}

public sealed class ProjectService(
    IProjectRepository projects,
    IWorkflowRepository workflows,
    WorkflowDefinitions definitions,
    TimeProvider time) : IProjectService
{
    public Task<IReadOnlyList<Project>> ListAsync(CancellationToken ct) => projects.ListAsync(ct);

    public async Task<Result<Project>> GetAsync(string key, CancellationToken ct) =>
        await projects.FindAsync(key, ct) is { } project ? project : NotFound(key);

    public async Task<Result<Project>> CreateAsync(
        string? key, string? name, string? workflowName, int? workflowVersion, User author, CancellationToken ct)
    {
        var problems = new Problems();
        if (string.IsNullOrWhiteSpace(key))
        {
            problems.Add("key", "Required.");
        }
        else if (!Project.IsKey(key))
        {
            problems.Add("key", "2 to 10 uppercase letters or digits, starting with a letter.");
        }

        problems.CheckLine("name", name, Project.MaxNameLength);
        var workflow = await FindWorkflowAsync(workflowName, workflowVersion, problems, ct);
        if (problems.Any)
        {
            return problems.ToError("project.invalid", "The project was not created.");
        }

        // Nothing happens to the workflow between here and the write, because a stored version is never changed or deleted.
        var added = new NewProject(key!, name!.Trim(), workflow!.Id, time.UtcNow(), author.Id);
        return await projects.AddAsync(added, ct) is { } id
            ? new Project(id, added.Key, added.Name, workflow, added.CreatedAtUtc, UserRef.To(author))
            : new Error(ErrorKind.Conflict, "project.keyTaken", $"There is already a project with the key '{key}'.");
    }

    public async Task<Result> DeleteAsync(string key, CancellationToken ct) =>
        await projects.DeleteAsync(key, ct) ? Result.Success : NotFound(key);

    public async Task<Result<DefinedWorkflow>> GetWorkflowAsync(string key, CancellationToken ct)
    {
        if (await projects.FindAsync(key, ct) is not { } project)
        {
            return NotFound(key);
        }

        var stored = await workflows.FindAsync(project.Workflow.Name, project.Workflow.Version, ct);
        return new DefinedWorkflow(project.Workflow, definitions.Of(stored!));
    }

    public async Task<Result<IReadOnlyList<ItemType>>> ListItemTypesAsync(string key, string? kind, CancellationToken ct)
    {
        ItemKind? wanted = kind switch
        {
            "item" => ItemKind.Item,
            "document" => ItemKind.Document,
            _ => null,
        };
        if (kind is not null && wanted is null)
        {
            var problems = new Problems();
            problems.Add("kind", "Has to be item or document.");
            return problems.ToError("itemTypes.invalidKind", "The item types were not listed.");
        }

        var workflow = await GetWorkflowAsync(key, ct);
        return workflow.IsSuccess
            ? workflow.Value.Definition.ItemTypes.Where(type => wanted is null || type.Kind == wanted).ToList()
            : workflow.Error;
    }

    private async Task<WorkflowVersion?> FindWorkflowAsync(string? name, int? version, Problems problems, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            problems.Add("workflow.name", "Required.");
            return null;
        }

        if (await workflows.FindAsync(name, version, ct) is { } found)
        {
            return found.Workflow;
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

    private static Error NotFound(string key) =>
        new(ErrorKind.NotFound, "project.notFound", $"Project '{key}' does not exist.");
}
