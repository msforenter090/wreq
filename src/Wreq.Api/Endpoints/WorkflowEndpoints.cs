using Wreq.Api.Security;
using Wreq.Core.Workflows;

namespace Wreq.Api.Endpoints;

public sealed record WorkflowResponse(string Name, int Version, string Hash, DateTime CreatedAtUtc)
{
    internal static WorkflowResponse From(WorkflowSummary s) => new(s.Name, s.Version, s.Hash, s.CreatedAtUtc);
}

public sealed record WorkflowDetailsResponse(string Name, int Version, string Hash, DateTime CreatedAtUtc, string Yaml, WorkflowDefinition Definition)
{
    internal static WorkflowDetailsResponse From(WorkflowDetails d) =>
        new(d.Summary.Name, d.Summary.Version, d.Summary.Hash, d.Summary.CreatedAtUtc, d.Yaml, d.Definition);
}

/// <summary>Result of a successful validation: the file is valid and this is what it defines.</summary>
public sealed record WorkflowValidationResponse(bool Valid, string Name, WorkflowDefinition Definition);

internal static class WorkflowEndpoints
{
    private const int MaxWorkflowFileBytes = 256 * 1024;

    public static void MapWorkflowEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/workflows").WithTags("Workflows");

        // Body is the raw YAML file. 201 when a new version was stored, 200 when the file matched the latest version.
        group.MapPost("/", async (HttpRequest request, IWorkflowService service, CancellationToken ct) =>
        {
            var yaml = await ReadWorkflowFileAsync(request, ct);
            if (yaml is null)
            {
                return TooLarge();
            }

            var result = await service.UploadAsync(yaml, ct);
            if (!result.IsSuccess)
            {
                return result.Error!.ToProblem();
            }

            var body = WorkflowResponse.From(result.Value!.Workflow);
            return result.Value.Created
                ? TypedResults.Created($"/workflows/{body.Name}/{body.Version}", body)
                : TypedResults.Ok(body);
        })
        .Accepts<string>("application/yaml", "text/yaml", "text/plain")
        .Produces<WorkflowResponse>(StatusCodes.Status201Created)
        .Produces<WorkflowResponse>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status413PayloadTooLarge);

        // Checks a workflow file without storing it: 200 with the parsed definition, or 400 with the errors by path.
        group.MapPost("/validate", async (HttpRequest request, IWorkflowService service, CancellationToken ct) =>
        {
            var yaml = await ReadWorkflowFileAsync(request, ct);
            if (yaml is null)
            {
                return TooLarge();
            }

            var result = service.Validate(yaml);
            return result.IsSuccess
                ? TypedResults.Ok(new WorkflowValidationResponse(true, result.Value!.Name, result.Value))
                : result.Error!.ToProblem();
        })
        .WithMetadata(new OnlyReadsAttribute())
        .Accepts<string>("application/yaml", "text/yaml", "text/plain")
        .Produces<WorkflowValidationResponse>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status413PayloadTooLarge);

        group.MapGet("/", async (IWorkflowService service, CancellationToken ct) =>
            TypedResults.Ok((await service.ListAsync(ct)).Select(WorkflowResponse.From)));

        group.MapGet("/{name}/{version:int}", async (string name, int version, IWorkflowService service, CancellationToken ct) =>
        {
            var result = await service.GetAsync(name, version, ct);
            return result.IsSuccess
                ? TypedResults.Ok(WorkflowDetailsResponse.From(result.Value!))
                : result.Error!.ToProblem();
        })
        .Produces<WorkflowDetailsResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>Reads the request body as text, or returns null when it is larger than the limit (also when no Content-Length is sent).</summary>
    private static async Task<string?> ReadWorkflowFileAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength > MaxWorkflowFileBytes)
        {
            return null;
        }

        using var reader = new StreamReader(request.Body);
        var buffer = new char[MaxWorkflowFileBytes + 1];
        var read = await reader.ReadBlockAsync(buffer, ct);
        return read > MaxWorkflowFileBytes ? null : new string(buffer, 0, read);
    }

    private static IResult TooLarge() =>
        TypedResults.Problem($"Workflow files are limited to {MaxWorkflowFileBytes / 1024} KB.", statusCode: StatusCodes.Status413PayloadTooLarge);
}
