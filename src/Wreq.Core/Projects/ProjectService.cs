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
    IProjectRepository projects, NewProjectCheck check, ProjectLoader loader, TimeProvider time) : IProjectService
{
    public Task<IReadOnlyList<Project>> ListAsync(CancellationToken ct) => projects.ListAsync(ct);

    public async Task<Result<Project>> GetAsync(string key, CancellationToken ct) =>
        await projects.FindAsync(key, ct) is { } project ? project : ProjectLoader.NotFound(key);

    public async Task<Result<Project>> CreateAsync(
        string? key, string? name, string? workflowName, int? workflowVersion, User author, CancellationToken ct)
    {
        var problems = new Problems();
        var workflow = (await check.ReadAsync(key, name, workflowName, workflowVersion, problems, ct))?.Workflow;
        if (problems.Any)
        {
            return problems.ToError("project.invalid", "The project was not created.");
        }

        // Nothing happens to the workflow between here and the write, because a stored version is never changed or deleted.
        var added = new NewProject(key!, name!.Trim(), workflow!.Id, time.UtcNow(), author.Id);
        if (await projects.AddAsync(added, ct) is { } id)
        {
            return new Project(id, added.Key, added.Name, workflow, added.CreatedAtUtc, UserRef.To(author));
        }

        problems.Add("key", $"There is already a project with the key '{key}'.");
        return problems.ToError("project.keyTaken", "The project was not created.") with { Kind = ErrorKind.Conflict };
    }

    public async Task<Result> DeleteAsync(string key, CancellationToken ct) =>
        await projects.DeleteAsync(key, ct) ? Result.Success : ProjectLoader.NotFound(key);

    public async Task<Result<DefinedWorkflow>> GetWorkflowAsync(string key, CancellationToken ct)
    {
        var loaded = await loader.LoadAsync(key, ct);
        return loaded.IsSuccess ? new DefinedWorkflow(loaded.Value.Project.Workflow, loaded.Value.Workflow) : loaded.Error;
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
}
