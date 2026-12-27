using Wreq.Core.Projects;

namespace Wreq.Api.Endpoints;

public sealed record WorkflowReference(string? Name, int? Version);

/// <param name="Workflow">Leave out <c>version</c> to pin the latest version.</param>
public sealed record CreateProjectRequest(string? Key, string? Name, WorkflowReference? Workflow);

public sealed record ProjectResponse(string Key, string Name, WorkflowReference Workflow, DateTime CreatedAtUtc)
{
    internal static ProjectResponse From(ProjectSummary p) =>
        new(p.Key, p.Name, new WorkflowReference(p.WorkflowName, p.WorkflowVersion), p.CreatedAtUtc);
}

internal static class ProjectEndpoints
{
    public static void MapProjectEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/projects").WithTags("Projects");

        group.MapPost("/", async (CreateProjectRequest request, IProjectService service, CancellationToken ct) =>
        {
            var result = await service.CreateAsync(
                new CreateProject(request.Key ?? "", request.Name ?? "", request.Workflow?.Name ?? "", request.Workflow?.Version),
                ct);
            if (!result.IsSuccess)
            {
                return result.Error!.ToProblem();
            }

            var body = ProjectResponse.From(result.Value!);
            return TypedResults.Created($"/projects/{body.Key}", body);
        })
        .Produces<ProjectResponse>(StatusCodes.Status201Created)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/", async (IProjectService service, CancellationToken ct) =>
            TypedResults.Ok((await service.ListAsync(ct)).Select(ProjectResponse.From)));

        group.MapGet("/{key}", async (string key, IProjectService service, CancellationToken ct) =>
        {
            var result = await service.GetAsync(key, ct);
            return result.IsSuccess ? TypedResults.Ok(ProjectResponse.From(result.Value!)) : result.Error!.ToProblem();
        })
        .Produces<ProjectResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        // The workflow version this project is pinned to.
        group.MapGet("/{key}/workflow", async (string key, IProjectService service, CancellationToken ct) =>
        {
            var result = await service.GetWorkflowAsync(key, ct);
            return result.IsSuccess ? TypedResults.Ok(WorkflowDetailsResponse.From(result.Value!)) : result.Error!.ToProblem();
        })
        .Produces<WorkflowDetailsResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
