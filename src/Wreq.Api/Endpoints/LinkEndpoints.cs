using Microsoft.AspNetCore.Http.HttpResults;
using Wreq.Api.Auth;
using Wreq.Api.Http;
using Wreq.Core.Links;

namespace Wreq.Api.Endpoints;

/// <param name="From">The item that depends on the other one.</param>
/// <param name="Suspect">The target has got a new version since the last review, so the link may not fit any more.</param>
/// <param name="ReviewedVersion">The version of the target that the link is known to fit.</param>
/// <param name="ReviewedAtUtc">Null when nobody has reviewed the link since it was made.</param>
public sealed record LinkAnswer(
    Guid Id,
    string Type,
    LinkEndAnswer From,
    LinkEndAnswer To,
    bool Suspect,
    int ReviewedVersion,
    DateTime CreatedAtUtc,
    UserAnswer CreatedBy,
    DateTime? ReviewedAtUtc,
    UserAnswer? ReviewedBy)
{
    public static LinkAnswer Of(TypedLink typed)
    {
        var link = typed.Link;
        return new(
            link.PublicId,
            link.Type,
            new LinkEndAnswer(link.From.PublicId, typed.FromNumber, link.From.Type, link.From.Version),
            new LinkEndAnswer(link.To.PublicId, typed.ToNumber, link.To.Type, link.To.Version),
            typed.IsSuspect,
            link.ReviewedVersion,
            link.CreatedAtUtc,
            UserAnswer.From(link.CreatedBy),
            link.ReviewedAtUtc,
            link.ReviewedBy is null ? null : UserAnswer.From(link.ReviewedBy));
    }
}

/// <param name="Number">For people, such as <c>REQ-42</c>.</param>
/// <param name="Version">The current version of the item.</param>
public sealed record LinkEndAnswer(Guid Id, string Number, string Type, int Version);

/// <param name="From">The id of the item that depends on the other one.</param>
public sealed record CreateLinkRequest(string? Type, string? From, string? To);

/// <param name="Version">The version of the target that was checked.</param>
public sealed record ReviewLinkRequest(int? Version);

public static class LinkEndpoints
{
    public static void MapLinks(this IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/projects/{key}/links")
            .WithTags("Links")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("", SearchAsync)
            .WithSummary("The links of a project, or those that fit all conditions")
            .WithConditions(
                "All conditions have to hold.",
                ("type", "The name of a link type"),
                ("item", "The id of an item that the link starts or ends at"),
                ("suspect", "`true` for links that have to be reviewed, `false` for the others"))
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost("", CreateAsync)
            .WithSummary("Link two items, from the one that depends to the one it depends on")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/{id}", GetAsync)
            .WithSummary("One link");

        group.MapDelete("/{id}", RemoveAsync)
            .WithSummary("Remove a link, unless it is the last one of a type that the workflow requires")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{id}/review", ReviewAsync)
            .WithSummary("Say that a link fits the current version of its target")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Ok<ListAnswer<LinkAnswer>>, ProblemHttpResult>> SearchAsync(
        string key, HttpRequest request, ILinkService links, CancellationToken ct)
    {
        var result = await links.SearchAsync(key, request.ReadConditions(), ct);
        return result.IsSuccess
            ? TypedResults.Ok(new ListAnswer<LinkAnswer>([.. result.Value.Select(LinkAnswer.Of)]))
            : result.Error.ToAnswer();
    }

    private static async Task<Results<Created<LinkAnswer>, ProblemHttpResult>> CreateAsync(
        string key, CreateLinkRequest request, HttpContext http, ILinkService links, CancellationToken ct)
    {
        var result = await links.CreateAsync(key, request.Type, request.From, request.To, http.Caller().User, ct);
        return result.IsSuccess
            ? TypedResults.Created($"/v1/projects/{key}/links/{result.Value.Link.PublicId}", LinkAnswer.Of(result.Value))
            : result.Error.ToAnswer();
    }

    private static async Task<Results<Ok<LinkAnswer>, ProblemHttpResult>> GetAsync(
        string key, string id, ILinkService links, CancellationToken ct)
    {
        var result = await links.GetAsync(key, id, ct);
        return result.IsSuccess ? TypedResults.Ok(LinkAnswer.Of(result.Value)) : result.Error.ToAnswer();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RemoveAsync(
        string key, string id, HttpContext http, ILinkService links, CancellationToken ct)
    {
        var result = await links.RemoveAsync(key, id, http.Caller().User, ct);
        return result.IsSuccess ? TypedResults.NoContent() : result.Error.ToAnswer();
    }

    private static async Task<Results<Ok<LinkAnswer>, ProblemHttpResult>> ReviewAsync(
        string key, string id, ReviewLinkRequest request, HttpContext http, ILinkService links, CancellationToken ct)
    {
        var result = await links.ReviewAsync(key, id, request.Version, http.Caller().User, ct);
        return result.IsSuccess ? TypedResults.Ok(LinkAnswer.Of(result.Value)) : result.Error.ToAnswer();
    }
}
