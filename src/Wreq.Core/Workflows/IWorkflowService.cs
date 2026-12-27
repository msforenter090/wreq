using Wreq.Core.Common;

namespace Wreq.Core.Workflows;

public interface IWorkflowService
{
    /// <summary>
    /// Stores a workflow file as a new version of the workflow it names. A changed file becomes version N+1;
    /// uploading a file identical to the latest version creates nothing.
    /// </summary>
    Task<Result<UploadedWorkflow>> UploadAsync(string yaml, CancellationToken ct = default);

    /// <summary>Parses and checks a workflow file without storing anything. Returns the parsed definition when it is valid.</summary>
    Result<WorkflowDefinition> Validate(string yaml);

    Task<IReadOnlyList<WorkflowSummary>> ListAsync(CancellationToken ct = default);

    Task<Result<WorkflowDetails>> GetAsync(string name, int version, CancellationToken ct = default);
}
