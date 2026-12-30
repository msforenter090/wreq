using System.Text.Json;
using Wreq.Core.Items;
using Wreq.Core.Users;

namespace Wreq.Api.Endpoints;

/// <param name="Type">The item type's name (<c>requirement</c>) or prefix (<c>REQ</c>).</param>
/// <param name="Path">The virtual path, e.g. <c>~/requirements/functional</c>; leave out for the project root.</param>
/// <param name="Fields">Field values by name: strings, or whole numbers for integer fields.</param>
/// <param name="Links">Links from the new item to existing items: item ids by link type, e.g. <c>{ "verifies": ["..."] }</c>.</param>
public sealed record CreateItemRequest(
    string? Type,
    string? Path,
    Dictionary<string, JsonElement>? Fields,
    Dictionary<string, List<Guid>?>? Links);

/// <param name="Revision">The item's revision as last read. 409 when the item has changed since.</param>
/// <param name="Path">Leave out to keep the current path.</param>
/// <param name="Fields">All fields of the item; fields left out are cleared.</param>
public sealed record UpdateItemRequest(int? Revision, string? Path, Dictionary<string, JsonElement>? Fields);

public sealed record ItemResponse(
    Guid Id,
    string Type,
    string Path,
    int Version,
    int Revision,
    string Status,
    IReadOnlyDictionary<string, object> Fields,
    DateTime CreatedAtUtc,
    UserReference CreatedBy,
    DateTime UpdatedAtUtc,
    UserReference UpdatedBy)
{
    internal static ItemResponse From(StoredItem i) => new(
        i.Id,
        i.Type,
        i.Path.ToString(),
        i.Version,
        i.Revision,
        i.Status,
        ToPlainValues(i.Fields),
        i.CreatedAtUtc,
        i.CreatedBy,
        i.UpdatedAtUtc,
        i.UpdatedBy);

    internal static Dictionary<string, object> ToPlainValues(IReadOnlyDictionary<string, FieldValue> fields) =>
        fields.ToDictionary(f => f.Key, f => f.Value.Value, StringComparer.Ordinal);
}

/// <param name="Revision">The item's revision as last read. 409 when the item has changed since.</param>
/// <param name="Status">One of the statuses the workflow declares for the item's type.</param>
public sealed record SetItemStatusRequest(int? Revision, string? Status);

/// <summary>One version of an item with its field values.</summary>
public sealed record ItemVersionResponse(
    int Version,
    string Status,
    IReadOnlyDictionary<string, object> Fields,
    DateTime CreatedAtUtc,
    UserReference CreatedBy)
{
    internal static ItemVersionResponse From(ItemVersionDetails v) =>
        new(v.Version, v.Status, ItemResponse.ToPlainValues(v.Fields), v.CreatedAtUtc, v.CreatedBy);
}

internal static class ItemEndpoints
{
    public static void MapItemEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/projects/{key}/items").WithTags("Items");

        group.MapPost("/", async (string key, CreateItemRequest request, IItemService service, CancellationToken ct) =>
        {
            var links = (request.Links ?? []).ToDictionary(l => l.Key, l => (IReadOnlyList<Guid>)(l.Value ?? []), StringComparer.Ordinal);
            var result = await service.CreateAsync(
                key, new CreateItem(request.Type ?? "", request.Path, ToValues(request.Fields), links), ct);
            if (!result.IsSuccess)
            {
                return result.Error!.ToProblem();
            }

            var body = ItemResponse.From(result.Value!);
            return TypedResults.Created($"/projects/{key}/items/{body.Id}", body);
        })
        .WithDescription("links holds the links from the new item: item ids by link type. Link types the workflow requires for the " +
                         "item's type must be there. The item and its links are stored together or not at all.")
        .Produces<ItemResponse>(StatusCodes.Status201Created)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);

        // Query: q (words), type, kind, path, status, and field conditions <prefix>:field.<name>=<value> (prefix * for every type).
        group.MapGet("/", async (string key, HttpRequest request, IItemService service, CancellationToken ct) =>
        {
            var search = ItemSearchParser.Parse(
                request.Query.Select(q => KeyValuePair.Create(q.Key, (IReadOnlyList<string?>)q.Value.ToArray())));
            if (!search.IsSuccess)
            {
                return search.Error!.ToProblem();
            }

            var result = await service.ListAsync(key, search.Value!, ct);
            return result.IsSuccess ? TypedResults.Ok(result.Value!.Select(ItemResponse.From)) : result.Error!.ToProblem();
        })
        .WithDescription("Filters: q (words that must all occur in the item's text, in any order and case), type (name or prefix), " +
                         "kind (item or document), path (includes sub-paths), status, " +
                         "and field conditions <prefix>:field.<name>=<value>, e.g. REQ:field.kind=functional or *:field.kind=functional.")
        .Produces<IEnumerable<ItemResponse>>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{id:guid}", async (string key, Guid id, IItemService service, CancellationToken ct) =>
        {
            var result = await service.GetAsync(key, id, ct);
            return result.IsSuccess ? TypedResults.Ok(ItemResponse.From(result.Value!)) : result.Error!.ToProblem();
        })
        .Produces<ItemResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{id:guid}", async (string key, Guid id, UpdateItemRequest request, IItemService service, CancellationToken ct) =>
        {
            var result = await service.UpdateAsync(key, id, new UpdateItem(request.Revision, request.Path, ToValues(request.Fields)), ct);
            return result.IsSuccess ? TypedResults.Ok(ItemResponse.From(result.Value!)) : result.Error!.ToProblem();
        })
        .WithDescription("Replaces all fields. revision is the item's revision as last read; if the item has changed since, the answer is 409. " +
                         "The current version is overwritten until it leaves the type's initial status for the first time; after that changed fields become a new version in the initial status, " +
                         "also when the item was set back to it. Changing only the path creates no version.")
        .Produces<ItemResponse>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{id:guid}/status", async (string key, Guid id, SetItemStatusRequest request, IItemService service, CancellationToken ct) =>
        {
            var result = await service.SetStatusAsync(key, id, request.Revision, request.Status ?? "", ct);
            return result.IsSuccess ? TypedResults.Ok(ItemResponse.From(result.Value!)) : result.Error!.ToProblem();
        })
        .WithDescription("Changes the status of the current version to any status the workflow declares for the item's type. " +
                         "revision is the item's revision as last read; if the item has changed since, the answer is 409.")
        .Produces<ItemResponse>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/{id:guid}/versions", async (string key, Guid id, IItemService service, CancellationToken ct) =>
        {
            var result = await service.ListVersionsAsync(key, id, ct);
            return result.IsSuccess ? TypedResults.Ok(result.Value!) : result.Error!.ToProblem();
        })
        .WithDescription("The item's versions, oldest first, without field values.")
        .Produces<IEnumerable<ItemVersionSummary>>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{id:guid}/versions/{version:int}", async (string key, Guid id, int version, IItemService service, CancellationToken ct) =>
        {
            var result = await service.GetVersionAsync(key, id, version, ct);
            return result.IsSuccess ? TypedResults.Ok(ItemVersionResponse.From(result.Value!)) : result.Error!.ToProblem();
        })
        .Produces<ItemVersionResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound);
    }

    // JSON to plain values for Core: strings stay strings, whole numbers become long, anything else is passed on
    // unchanged so the validator reports it as the wrong type.
    private static Dictionary<string, object?> ToValues(Dictionary<string, JsonElement>? fields) =>
        (fields ?? []).ToDictionary(
            f => f.Key,
            f => f.Value.ValueKind switch
            {
                JsonValueKind.String => f.Value.GetString(),
                JsonValueKind.Number when f.Value.TryGetInt64(out var number) => number,
                JsonValueKind.Null => null,
                _ => (object?)f.Value.Clone(),
            },
            StringComparer.Ordinal);
}
