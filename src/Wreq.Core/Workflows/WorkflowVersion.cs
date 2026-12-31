using Wreq.Core.Users;

namespace Wreq.Core.Workflows;

/// <summary>One stored version of a workflow. It never changes, and is never deleted.</summary>
/// <param name="Id">The key in the database. It never leaves the server.</param>
public sealed record WorkflowVersion(int Id, string Name, int Version, DateTime CreatedAtUtc, UserRef CreatedBy);

/// <param name="File">The file as it was uploaded, with its comments.</param>
public sealed record WorkflowFile(WorkflowVersion Workflow, string File);

public sealed record NewWorkflow(string Name, int Version, string File, DateTime CreatedAtUtc, int CreatedById);

public interface IWorkflowRepository
{
    /// <summary>Every version of every workflow, ordered by name and version.</summary>
    Task<IReadOnlyList<WorkflowVersion>> ListAsync(CancellationToken ct);

    /// <param name="version">Null for the latest one.</param>
    Task<WorkflowFile?> FindAsync(string name, int? version, CancellationToken ct);

    /// <returns>The key in the database, or null when the workflow has this version already.</returns>
    Task<int?> AddAsync(NewWorkflow workflow, CancellationToken ct);
}
