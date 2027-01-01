using Microsoft.AspNetCore.Http.HttpResults;
using Wreq.Api.Auth;
using Wreq.Api.Http;
using Wreq.Core.Workflows;

namespace Wreq.Api.Endpoints;

public sealed record WorkflowAnswer(string Name, int Version, DateTime CreatedAtUtc, UserAnswer CreatedBy)
{
    public static WorkflowAnswer From(WorkflowVersion workflow) =>
        new(workflow.Name, workflow.Version, workflow.CreatedAtUtc, UserAnswer.From(workflow.CreatedBy));
}

/// <summary>What a workflow file declares, everything in the order of the file.</summary>
public sealed record WorkflowDefinitionAnswer(
    string Name,
    IReadOnlyList<RoleAnswer> Roles,
    IReadOnlyList<FlowStepAnswer> Flow,
    IReadOnlyList<ItemTypeAnswer> ItemTypes,
    IReadOnlyList<LinkTypeAnswer> LinkTypes)
{
    public static WorkflowDefinitionAnswer From(WorkflowDefinition definition) => new(
        definition.Name,
        [.. definition.Roles.Select(RoleAnswer.From)],
        [.. definition.Flow.Steps.Select(FlowStepAnswer.Of)],
        [.. definition.ItemTypes.Select(ItemTypeAnswer.From)],
        [.. definition.LinkTypes.Select(LinkTypeAnswer.FromType)]);
}

public sealed record DefinedWorkflowAnswer(
    string Name,
    int Version,
    DateTime CreatedAtUtc,
    UserAnswer CreatedBy,
    IReadOnlyList<RoleAnswer> Roles,
    IReadOnlyList<FlowStepAnswer> Flow,
    IReadOnlyList<ItemTypeAnswer> ItemTypes,
    IReadOnlyList<LinkTypeAnswer> LinkTypes)
{
    public static DefinedWorkflowAnswer From(DefinedWorkflow defined)
    {
        var (name, version, createdAtUtc, createdBy) = WorkflowAnswer.From(defined.Workflow);
        var (_, roles, flow, itemTypes, linkTypes) = WorkflowDefinitionAnswer.From(defined.Definition);
        return new(name, version, createdAtUtc, createdBy, roles, flow, itemTypes, linkTypes);
    }
}

/// <param name="Can">Some of <c>create</c>, <c>edit</c>, <c>link</c>, <c>review-links</c> and <c>remove</c>.</param>
public sealed record RoleAnswer(string Name, IReadOnlyList<string> Can)
{
    public static RoleAnswer From(Role role) => new(role.Name, role.Can);
}

/// <summary>A change of the status that is possible. Every item starts as <c>draft</c>, and ends as <c>obsolete</c>.</summary>
/// <param name="Roles">Those that can do it. Users have no roles yet, so everybody can.</param>
public sealed record FlowStepAnswer(string From, string To, IReadOnlyList<string> Roles)
{
    public static FlowStepAnswer Of(FlowStep step) => new(step.From, step.To, step.Roles);
}

/// <param name="Kind"><c>item</c> or <c>document</c>.</param>
public sealed record ItemTypeAnswer(string Name, string Kind, string Prefix, IReadOnlyList<FieldAnswer> Fields)
{
    public static ItemTypeAnswer From(ItemType type) => new(
        type.Name,
        type.Kind.ToString().ToLowerInvariant(),
        type.Prefix,
        [.. type.Fields.Select(FieldAnswer.From)]);
}

/// <param name="Type"><c>string</c>, <c>markdown</c>, <c>enum</c> or <c>integer</c>.</param>
/// <param name="Values">The allowed values of an enum, otherwise empty.</param>
public sealed record FieldAnswer(string Name, string Type, bool Required, IReadOnlyList<string> Values, long? Min, long? Max)
{
    public static FieldAnswer From(Field field) =>
        new(field.Name, field.Type.ToString().ToLowerInvariant(), field.IsRequired, field.Values, field.Min, field.Max);
}

public sealed record LinkTypeAnswer(string Name, string From, string To, bool SuspectOnChange, bool Required)
{
    public static LinkTypeAnswer FromType(LinkType type) =>
        new(type.Name, type.From, type.To, type.SuspectOnChange, type.IsRequired);
}

public static class WorkflowEndpoints
{
    public static void MapWorkflows(this IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/workflows")
            .WithTags("Workflows")
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("", ListAsync)
            .WithSummary("Every version of every workflow");

        group.MapGet("/{name}/{version}", GetAsync)
            .WithSummary("The definition of one version")
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("", UploadAsync)
            .WithSummary("Store a workflow file as the next version, unless it is the same as the latest one")
            .AcceptsWorkflowFile()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/validate", ValidateAsync)
            .WithSummary("Check a workflow file without storing it")
            .AcceptsWorkflowFile()
            .AllowAgents();
    }

    private static RouteHandlerBuilder AcceptsWorkflowFile(this RouteHandlerBuilder endpoint) => endpoint
        .Accepts<string>("application/yaml", "text/yaml", "text/plain")
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
        .ProducesProblem(StatusCodes.Status415UnsupportedMediaType);

    private static async Task<Ok<ListAnswer<WorkflowAnswer>>> ListAsync(IWorkflowService workflows, CancellationToken ct) =>
        TypedResults.Ok(new ListAnswer<WorkflowAnswer>([.. (await workflows.ListAsync(ct)).Select(WorkflowAnswer.From)]));

    private static async Task<Results<Ok<DefinedWorkflowAnswer>, ProblemHttpResult>> GetAsync(
        string name, string version, IWorkflowService workflows, CancellationToken ct)
    {
        var result = await workflows.GetAsync(name, version, ct);
        return result.IsSuccess ? TypedResults.Ok(DefinedWorkflowAnswer.From(result.Value)) : result.Error.ToAnswer();
    }

    private static async Task<Results<Created<WorkflowAnswer>, Ok<WorkflowAnswer>, ProblemHttpResult>> UploadAsync(
        HttpContext http, IWorkflowService workflows, CancellationToken ct)
    {
        if (await http.Request.ReadFileAsync(WorkflowService.MaxFileKilobytes, ct) is not { } file)
        {
            return ErrorAnswers.TooLarge(WorkflowService.MaxFileKilobytes);
        }

        var result = await workflows.UploadAsync(file, http.Caller().User, ct);
        if (!result.IsSuccess)
        {
            return result.Error.ToAnswer();
        }

        var answer = WorkflowAnswer.From(result.Value.Workflow);
        return result.Value.IsNew
            ? TypedResults.Created($"/v1/workflows/{answer.Name}/{answer.Version}", answer)
            : TypedResults.Ok(answer);
    }

    private static async Task<Results<Ok<WorkflowDefinitionAnswer>, ProblemHttpResult>> ValidateAsync(
        HttpRequest request, IWorkflowService workflows, CancellationToken ct)
    {
        if (await request.ReadFileAsync(WorkflowService.MaxFileKilobytes, ct) is not { } file)
        {
            return ErrorAnswers.TooLarge(WorkflowService.MaxFileKilobytes);
        }

        var result = workflows.Check(file);
        return result.IsSuccess ? TypedResults.Ok(WorkflowDefinitionAnswer.From(result.Value)) : result.Error.ToAnswer();
    }
}
