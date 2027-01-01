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

    /// <summary>
    /// Takes over another version of its workflow, in which only the roles and the flow are different. Then everything that is stored
    /// also fits that version.
    /// </summary>
    Task<Result<Project>> ChangeWorkflowAsync(string key, int? version, CancellationToken ct);

    /// <param name="kind"><c>item</c>, <c>document</c>, or null for both.</param>
    Task<Result<IReadOnlyList<ItemType>>> ListItemTypesAsync(string key, string? kind, CancellationToken ct);
}

public sealed class ProjectService(
    IProjectRepository projects, NewProjectCheck check, ProjectLoader loader, WorkflowDefinitions definitions, TimeProvider time)
    : IProjectService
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

    public async Task<Result<Project>> ChangeWorkflowAsync(string key, int? version, CancellationToken ct)
    {
        var loaded = await loader.LoadAsync(key, ct);
        if (!loaded.IsSuccess)
        {
            return loaded.Error;
        }

        var (project, workflow) = loaded.Value;
        var problems = new Problems();
        if (version is null)
        {
            problems.Add("version", "Required. It is the version of the workflow that the project gets.");
        }

        var wanted = version is null ? null : await check.FindWorkflowAsync(project.Workflow.Name, version, problems, ct);
        if (wanted is null)
        {
            return problems.ToError("project.invalid", "The project keeps its workflow.");
        }

        if (wanted.Workflow.Id == project.Workflow.Id)
        {
            return project;
        }

        var others = workflow.FindOtherTypes(definitions.Of(wanted));
        if (others.Count > 0)
        {
            return new Error(
                ErrorKind.Conflict,
                "project.otherTypes",
                $"Version {version} of the workflow '{wanted.Workflow.Name}' has other item types or link types than the project: "
                + $"{string.Join(", ", others)}. A project can only take over a version in which the roles or the flow are different.");
        }

        // What somebody does to an item at this moment was possible in one of the two versions, and fits both.
        return await projects.ChangeWorkflowAsync(project.Id, project.Workflow.Id, wanted.Workflow.Id, ct)
            ? project with { Workflow = wanted.Workflow }
            : new Error(
                ErrorKind.Conflict,
                "project.concurrentUpdate",
                $"The project '{key}' got another workflow or was deleted at the same moment. Read it again, then decide.");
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
