using Wreq.Core.Common;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;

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

        // Deletes the project with its items, their versions and links, for good. The workflow stays.
        group.MapDelete("/{key}", async (string key, IProjectService service, CancellationToken ct) =>
        {
            var result = await service.DeleteAsync(key, ct);
            return result.IsSuccess ? TypedResults.NoContent() : result.Error!.ToProblem();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound);

        // The workflow version this project is pinned to.
        group.MapGet("/{key}/workflow", async (string key, IProjectService service, CancellationToken ct) =>
        {
            var result = await service.GetWorkflowAsync(key, ct);
            return result.IsSuccess ? TypedResults.Ok(WorkflowDetailsResponse.From(result.Value!)) : result.Error!.ToProblem();
        })
        .Produces<WorkflowDetailsResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        // The item types of the pinned workflow version; ?kind=document lists only the document types.
        group.MapGet("/{key}/item-types", async (string key, string? kind, IProjectService service, CancellationToken ct) =>
        {
            if (!TryParseKind(kind, out var filter))
            {
                return Error.Validation("itemTypes.invalidKind", "The query is not valid.", [new ValidationError("kind", "Use item or document.")])
                    .ToProblem();
            }

            var result = await service.GetItemTypesAsync(key, filter, ct);
            return result.IsSuccess ? TypedResults.Ok(result.Value!) : result.Error!.ToProblem();
        })
        .Produces<IReadOnlyList<ItemTypeDefinition>>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static bool TryParseKind(string? value, out ItemKind? kind)
    {
        kind = value switch
        {
            "item" => ItemKind.Item,
            "document" => ItemKind.Document,
            _ => null,
        };
        return value is null || kind is not null;
    }
}
