using Wreq.Core.Common;

namespace Wreq.Core.Workflows;

public sealed class WorkflowService(IWorkflowRepository workflows, TimeProvider clock) : IWorkflowService
{
    // Deliberately does not touch the repository: validation must never store or read anything.
    public Result<WorkflowDefinition> Validate(string yaml) => WorkflowParser.Parse(yaml);

    public async Task<Result<UploadedWorkflow>> UploadAsync(string yaml, CancellationToken ct = default)
    {
        var parsed = WorkflowParser.Parse(yaml);
        if (!parsed.IsSuccess)
        {
            return parsed.Error!;
        }

        var name = parsed.Value!.Name;
        var hash = WorkflowHash.Compute(yaml);
        var latest = await workflows.GetLatestAsync(name, ct);
        if (latest is not null && latest.Hash == hash)
        {
            return new UploadedWorkflow(WorkflowSummary.From(latest), Created: false);
        }

        var workflow = new StoredWorkflow(name, (latest?.Version ?? 0) + 1, yaml, hash, clock.GetUtcNow().UtcDateTime);
        if (!await workflows.TryAddAsync(workflow, ct))
        {
            // Another upload took the same version number first.
            return Error.Conflict("workflow.concurrentUpload", $"Workflow '{name}' was changed by another upload. Try again.");
        }

        return new UploadedWorkflow(WorkflowSummary.From(workflow), Created: true);
    }

    public async Task<IReadOnlyList<WorkflowSummary>> ListAsync(CancellationToken ct = default) =>
        [.. (await workflows.ListAsync(ct)).Select(WorkflowSummary.From)];

    public async Task<Result<WorkflowDetails>> GetAsync(string name, int version, CancellationToken ct = default)
    {
        var workflow = await workflows.GetAsync(name, version, ct);
        return workflow is null
            ? Error.NotFound("workflow.notFound", $"Workflow '{name}' version {version} does not exist.")
            : ToDetails(workflow);
    }

    internal static WorkflowDetails ToDetails(StoredWorkflow workflow)
    {
        // Stored files were validated on upload, so parsing fails only if the database was edited by hand.
        var parsed = WorkflowParser.Parse(workflow.Yaml);
        if (!parsed.IsSuccess)
        {
            throw new InvalidOperationException($"Stored workflow '{workflow.Name}' version {workflow.Version} is no longer valid.");
        }

        return new WorkflowDetails(WorkflowSummary.From(workflow), workflow.Yaml, parsed.Value!);
    }
}
