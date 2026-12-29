using Wreq.Core.Links;

namespace Wreq.Api.Endpoints;

/// <param name="Type">The link type, e.g. <c>verifies</c>.</param>
/// <param name="From">The id of the item the link starts at.</param>
/// <param name="To">The id of the item the link points to.</param>
public sealed record CreateLinkRequest(string? Type, Guid? From, Guid? To);

/// <param name="Version">The version of the link's target that was checked. 409 when it is not the current one.</param>
public sealed record ReviewLinkRequest(int? Version);

internal static class LinkEndpoints
{
    public static void MapLinkEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/projects/{key}/links").WithTags("Links");

        group.MapPost("/", async (string key, CreateLinkRequest request, ILinkService service, CancellationToken ct) =>
        {
            var result = await service.CreateAsync(key, new CreateLink(request.Type ?? "", request.From, request.To), ct);
            return result.IsSuccess
                ? TypedResults.Created($"/projects/{key}/links/{result.Value!.Id}", result.Value)
                : result.Error!.ToProblem();
        })
        .Produces<Link>(StatusCodes.Status201Created)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        // ?item=<id> lists the links that start or end at that item; ?type=verifies only links of one type;
        // ?suspect=true only links whose target changed since they were last reviewed.
        group.MapGet("/", async (string key, Guid? item, string? type, bool? suspect, ILinkService service, CancellationToken ct) =>
        {
            var result = await service.ListAsync(key, item, type, suspect, ct);
            return result.IsSuccess ? TypedResults.Ok(result.Value!) : result.Error!.ToProblem();
        })
        .Produces<IReadOnlyList<Link>>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{id:guid}", async (string key, Guid id, ILinkService service, CancellationToken ct) =>
        {
            var result = await service.GetAsync(key, id, ct);
            return result.IsSuccess ? TypedResults.Ok(result.Value!) : result.Error!.ToProblem();
        })
        .Produces<Link>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{id:guid}/review", async (string key, Guid id, ReviewLinkRequest request, ILinkService service, CancellationToken ct) =>
        {
            var result = await service.ReviewAsync(key, id, request.Version, ct);
            return result.IsSuccess ? TypedResults.Ok(result.Value!) : result.Error!.ToProblem();
        })
        .WithDescription("Marks the link reviewed against the given version of its target, so it is no longer suspect. 409 when that is " +
                         "not the target's current version, or while the target is in its type's initial status.")
        .Produces<Link>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        // Removes the link; it is kept in the database for history. The last link of a required type cannot be removed.
        group.MapDelete("/{id:guid}", async (string key, Guid id, ILinkService service, CancellationToken ct) =>
        {
            var result = await service.RemoveAsync(key, id, ct);
            return result.IsSuccess ? TypedResults.NoContent() : result.Error!.ToProblem();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
