using Wreq.Core.Links;

namespace Wreq.Api.Endpoints;

/// <param name="Type">The link type, e.g. <c>verifies</c>.</param>
/// <param name="From">The id of the item the link starts at.</param>
/// <param name="To">The id of the item the link points to.</param>
public sealed record CreateLinkRequest(string? Type, Guid? From, Guid? To);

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

        // ?item=<id> lists the links that start or end at that item; ?type=verifies only links of one type.
        group.MapGet("/", async (string key, Guid? item, string? type, ILinkService service, CancellationToken ct) =>
        {
            var result = await service.ListAsync(key, item, type, ct);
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
