using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.OpenApi;
using Wreq.Api.Auth;
using Wreq.Api.Http;
using Wreq.Core.Items;
using Wreq.Core.Workflows;

namespace Wreq.Api.Endpoints;

/// <param name="Number">For people, such as <c>REQ-42</c>. Addresses use the id.</param>
/// <param name="VersionOpen">The version has never left its initial status, so the next change of a field overwrites it.</param>
/// <param name="Revision">A change has to say which revision it is based on.</param>
/// <param name="Fields">The fields that have a value: a number for the type integer, otherwise a text.</param>
public sealed record ItemAnswer(
    Guid Id,
    string Number,
    string Type,
    string Path,
    int Version,
    bool VersionOpen,
    string Status,
    int Revision,
    IReadOnlyDictionary<string, object> Fields,
    DateTime CreatedAtUtc,
    UserAnswer CreatedBy,
    DateTime UpdatedAtUtc,
    UserAnswer UpdatedBy)
{
    public static ItemAnswer From(TypedItem typed)
    {
        var item = typed.Item;
        return new(
            item.PublicId,
            typed.Number,
            item.Type,
            item.Path,
            item.Version.Version,
            item.Version.IsOpen,
            item.Version.Status,
            item.Revision,
            FieldsOf(typed.Type, item.Fields),
            item.CreatedAtUtc,
            UserAnswer.From(item.CreatedBy),
            item.UpdatedAtUtc,
            UserAnswer.From(item.UpdatedBy));
    }

    /// <summary>In the order of the workflow, so that the title comes first and not somewhere in between.</summary>
    internal static IReadOnlyDictionary<string, object> FieldsOf(ItemType type, IReadOnlyDictionary<string, FieldValue> values)
    {
        var fields = new Dictionary<string, object>();
        foreach (var field in type.Fields.Where(field => values.ContainsKey(field.Name)))
        {
            fields[field.Name] = values[field.Name] switch
            {
                TextValue text => text.Text,
                MarkdownValue markdown => markdown.Text,
                IntegerValue integer => integer.Number,
                var other => throw new InvalidOperationException($"Unknown kind of value: {other}"),
            };
        }

        return fields;
    }
}

public sealed record ItemVersionAnswer(int Version, string Status, bool Open, DateTime CreatedAtUtc, UserAnswer CreatedBy)
{
    public static ItemVersionAnswer From(ItemVersion version) =>
        new(version.Version, version.Status, version.IsOpen, version.CreatedAtUtc, UserAnswer.From(version.CreatedBy));
}

public sealed record FullItemVersionAnswer(
    int Version,
    string Status,
    bool Open,
    DateTime CreatedAtUtc,
    UserAnswer CreatedBy,
    IReadOnlyDictionary<string, object> Fields)
{
    public static FullItemVersionAnswer From(TypedVersion typed)
    {
        var (version, status, isOpen, createdAtUtc, createdBy) = ItemVersionAnswer.From(typed.Version);
        return new(version, status, isOpen, createdAtUtc, createdBy, ItemAnswer.FieldsOf(typed.Type, typed.Fields));
    }
}

public sealed record StatusChangeAnswer(int Version, string From, string To, DateTime ChangedAtUtc, UserAnswer ChangedBy)
{
    public static StatusChangeAnswer Of(StatusChange change) =>
        new(change.Version, change.From, change.To, change.ChangedAtUtc, UserAnswer.From(change.ChangedBy));
}

/// <param name="Type">The name of the item type, or its prefix.</param>
/// <param name="Path">Without it, the item is at the root <c>~</c>.</param>
public sealed record CreateItemRequest(string? Type, string? Path, Dictionary<string, JsonElement>? Fields);

/// <param name="Revision">The revision of the item that this change is based on.</param>
/// <param name="Path">Without it, the item stays where it is.</param>
/// <param name="Fields">All fields. One that is left out has no value afterwards.</param>
public sealed record UpdateItemRequest(int? Revision, string? Path, Dictionary<string, JsonElement>? Fields);

public sealed record ChangeStatusRequest(int? Revision, string? Status);

public static class ItemEndpoints
{
    public static void MapItems(this IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/projects/{key}/items")
            .WithTags("Items")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("", SearchAsync)
            .WithSummary("The items of a project, or those that fit all conditions")
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                Describe(operation);
                return Task.CompletedTask;
            })
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost("", CreateAsync)
            .WithSummary("Create an item, which starts in the initial status of its type")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapGet("/{id}", GetAsync)
            .WithSummary("One item with its current version");

        group.MapPut("/{id}", UpdateAsync)
            .WithSummary("Replace the fields of an item, or move it. Changed fields start a new version, unless the current one is open")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{id}/status", ChangeStatusAsync)
            .WithSummary("Change the status of the current version")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/{id}/versions", ListVersionsAsync)
            .WithSummary("All versions of an item, oldest first");

        group.MapGet("/{id}/versions/{version}", GetVersionAsync)
            .WithSummary("One version of an item with its fields");

        group.MapGet("/{id}/status-changes", ListStatusChangesAsync)
            .WithSummary("All changes of the status of an item, oldest first");
    }

    /// <summary>The conditions are read by the service, so the description of the API does not know them by itself.</summary>
    private static void Describe(OpenApiOperation operation)
    {
        operation.Description = "All conditions have to hold. Besides those below, a field can be compared with "
            + "`REQ:field.kind=functional` for the items of one type, or `*:field.priority=must` for those of all types.";
        operation.Parameters ??= [];
        foreach (var (name, description) in new[]
        {
            ("q", "Words that all have to be in the title or the Markdown fields, or the number of an item such as `REQ-42`"),
            ("type", "The name of an item type, or its prefix"),
            ("kind", "`item` or `document`"),
            ("path", "Items at this path and below it"),
            ("status", "The status of the current version"),
        })
        {
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = name,
                In = ParameterLocation.Query,
                Description = description,
                Schema = new OpenApiSchema { Type = JsonSchemaType.String },
            });
        }
    }

    private static async Task<Results<Ok<ListAnswer<ItemAnswer>>, ProblemHttpResult>> SearchAsync(
        string key, HttpRequest request, IItemService items, CancellationToken ct)
    {
        var conditions = request.Query
            .SelectMany(parameter => parameter.Value, (parameter, value) => KeyValuePair.Create(parameter.Key, value ?? ""))
            .ToList();
        var result = await items.SearchAsync(key, conditions, ct);
        return result.IsSuccess
            ? TypedResults.Ok(new ListAnswer<ItemAnswer>([.. result.Value.Select(ItemAnswer.From)]))
            : result.Error.ToAnswer();
    }

    private static async Task<Results<Created<ItemAnswer>, ProblemHttpResult>> CreateAsync(
        string key, CreateItemRequest request, HttpContext http, IItemService items, CancellationToken ct)
    {
        var content = new ItemContent(request.Path, ToValues(request.Fields));
        var result = await items.CreateAsync(key, request.Type, content, http.Caller().User, ct);
        return result.IsSuccess
            ? TypedResults.Created($"/v1/projects/{key}/items/{result.Value.Item.PublicId}", ItemAnswer.From(result.Value))
            : result.Error.ToAnswer();
    }

    private static async Task<Results<Ok<ItemAnswer>, ProblemHttpResult>> GetAsync(
        string key, string id, IItemService items, CancellationToken ct) =>
        ToAnswer(await items.GetAsync(key, id, ct));

    private static async Task<Results<Ok<ItemAnswer>, ProblemHttpResult>> UpdateAsync(
        string key, string id, UpdateItemRequest request, HttpContext http, IItemService items, CancellationToken ct) =>
        ToAnswer(await items.UpdateAsync(
            key, id, request.Revision, new ItemContent(request.Path, ToValues(request.Fields)), http.Caller().User, ct));

    private static async Task<Results<Ok<ItemAnswer>, ProblemHttpResult>> ChangeStatusAsync(
        string key, string id, ChangeStatusRequest request, HttpContext http, IItemService items, CancellationToken ct) =>
        ToAnswer(await items.ChangeStatusAsync(key, id, request.Revision, request.Status, http.Caller().User, ct));

    private static async Task<Results<Ok<ListAnswer<ItemVersionAnswer>>, ProblemHttpResult>> ListVersionsAsync(
        string key, string id, IItemService items, CancellationToken ct)
    {
        var result = await items.ListVersionsAsync(key, id, ct);
        return result.IsSuccess
            ? TypedResults.Ok(new ListAnswer<ItemVersionAnswer>([.. result.Value.Select(ItemVersionAnswer.From)]))
            : result.Error.ToAnswer();
    }

    private static async Task<Results<Ok<FullItemVersionAnswer>, ProblemHttpResult>> GetVersionAsync(
        string key, string id, string version, IItemService items, CancellationToken ct)
    {
        var result = await items.GetVersionAsync(key, id, version, ct);
        return result.IsSuccess ? TypedResults.Ok(FullItemVersionAnswer.From(result.Value)) : result.Error.ToAnswer();
    }

    private static async Task<Results<Ok<ListAnswer<StatusChangeAnswer>>, ProblemHttpResult>> ListStatusChangesAsync(
        string key, string id, IItemService items, CancellationToken ct)
    {
        var result = await items.ListStatusChangesAsync(key, id, ct);
        return result.IsSuccess
            ? TypedResults.Ok(new ListAnswer<StatusChangeAnswer>([.. result.Value.Select(StatusChangeAnswer.Of)]))
            : result.Error.ToAnswer();
    }

    private static Results<Ok<ItemAnswer>, ProblemHttpResult> ToAnswer(Wreq.Core.Result<TypedItem> result) =>
        result.IsSuccess ? TypedResults.Ok(ItemAnswer.From(result.Value)) : result.Error.ToAnswer();

    /// <summary>The services know texts and whole numbers. Everything else goes on as it is, and is refused at its field.</summary>
    private static Dictionary<string, object?>? ToValues(Dictionary<string, JsonElement>? fields) =>
        fields?.ToDictionary(field => field.Key, field => field.Value switch
        {
            { ValueKind: JsonValueKind.Null } => null,
            { ValueKind: JsonValueKind.String } text => ToText(text),
            { ValueKind: JsonValueKind.Number } number when number.TryGetInt64(out var whole) => whole,
            var other => (object?)other,
        });

    private static object? ToText(JsonElement json)
    {
        try
        {
            return json.GetString();
        }
        catch (InvalidOperationException)
        {
            // An escape such as \ud800 is only half a character. So this is no text, and is refused at its field.
            return json;
        }
    }
}
