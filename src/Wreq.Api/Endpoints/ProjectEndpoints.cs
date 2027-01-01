using Microsoft.AspNetCore.Http.HttpResults;
using Wreq.Api.Auth;
using Wreq.Api.Http;
using Wreq.Core.Projects;

namespace Wreq.Api.Endpoints;

public sealed record ProjectAnswer(
    string Key, string Name, ProjectWorkflowAnswer Workflow, DateTime CreatedAtUtc, UserAnswer CreatedBy)
{
    public static ProjectAnswer From(Project project) => new(
        project.Key,
        project.Name,
        new ProjectWorkflowAnswer(project.Workflow.Name, project.Workflow.Version),
        project.CreatedAtUtc,
        UserAnswer.From(project.CreatedBy));
}

/// <summary>The version of a workflow that a project is pinned to.</summary>
public sealed record ProjectWorkflowAnswer(string Name, int Version);

public sealed record CreateProjectRequest(string? Key, string? Name, ProjectWorkflowRequest? Workflow);

/// <param name="Version">Without it, the project gets the latest version.</param>
public sealed record ProjectWorkflowRequest(string? Name, int? Version);

public sealed record ChangeWorkflowRequest(int? Version);

public static class ProjectEndpoints
{
    public static void MapProjects(this IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/projects")
            .WithTags("Projects")
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("", ListAsync)
            .WithSummary("All projects");

        group.MapPost("", CreateAsync)
            .WithSummary("Create a project on a version of a workflow")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/{key}", GetAsync)
            .WithSummary("One project")
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{key}", DeleteAsync)
            .WithSummary("Delete a project with everything in it. Nothing is kept to bring it back")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{key}/workflow", GetWorkflowAsync)
            .WithSummary("The definition of the workflow version that the project is pinned to")
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{key}/workflow", ChangeWorkflowAsync)
            .WithSummary("Take over another version of the same workflow, in which only the roles and the flow are different")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/{key}/item-types", ListItemTypesAsync)
            .WithSummary("The item types of a project: all, or only those of the kind item or document")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Ok<ListAnswer<ProjectAnswer>>> ListAsync(IProjectService projects, CancellationToken ct) =>
        TypedResults.Ok(new ListAnswer<ProjectAnswer>([.. (await projects.ListAsync(ct)).Select(ProjectAnswer.From)]));

    private static async Task<Results<Created<ProjectAnswer>, ProblemHttpResult>> CreateAsync(
        CreateProjectRequest request, HttpContext http, IProjectService projects, CancellationToken ct)
    {
        var result = await projects.CreateAsync(
            request.Key, request.Name, request.Workflow?.Name, request.Workflow?.Version, http.Caller().User, ct);
        return result.IsSuccess
            ? TypedResults.Created($"/v1/projects/{result.Value.Key}", ProjectAnswer.From(result.Value))
            : result.Error.ToAnswer();
    }

    private static async Task<Results<Ok<ProjectAnswer>, ProblemHttpResult>> GetAsync(
        string key, IProjectService projects, CancellationToken ct)
    {
        var result = await projects.GetAsync(key, ct);
        return result.IsSuccess ? TypedResults.Ok(ProjectAnswer.From(result.Value)) : result.Error.ToAnswer();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        string key, IProjectService projects, CancellationToken ct)
    {
        var result = await projects.DeleteAsync(key, ct);
        return result.IsSuccess ? TypedResults.NoContent() : result.Error.ToAnswer();
    }

    private static async Task<Results<Ok<DefinedWorkflowAnswer>, ProblemHttpResult>> GetWorkflowAsync(
        string key, IProjectService projects, CancellationToken ct)
    {
        var result = await projects.GetWorkflowAsync(key, ct);
        return result.IsSuccess ? TypedResults.Ok(DefinedWorkflowAnswer.From(result.Value)) : result.Error.ToAnswer();
    }

    private static async Task<Results<Ok<ProjectAnswer>, ProblemHttpResult>> ChangeWorkflowAsync(
        string key, ChangeWorkflowRequest request, IProjectService projects, CancellationToken ct)
    {
        var result = await projects.ChangeWorkflowAsync(key, request.Version, ct);
        return result.IsSuccess ? TypedResults.Ok(ProjectAnswer.From(result.Value)) : result.Error.ToAnswer();
    }

    private static async Task<Results<Ok<ListAnswer<ItemTypeAnswer>>, ProblemHttpResult>> ListItemTypesAsync(
        string key, string? kind, IProjectService projects, CancellationToken ct)
    {
        var result = await projects.ListItemTypesAsync(key, kind, ct);
        return result.IsSuccess
            ? TypedResults.Ok(new ListAnswer<ItemTypeAnswer>([.. result.Value.Select(ItemTypeAnswer.From)]))
            : result.Error.ToAnswer();
    }
}
