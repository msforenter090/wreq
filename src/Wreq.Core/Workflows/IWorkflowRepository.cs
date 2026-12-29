namespace Wreq.Core.Workflows;

/// <summary>Data provider for workflow versions. Versions are only ever added, never changed.</summary>
public interface IWorkflowRepository
{
    Task<StoredWorkflow?> GetLatestAsync(string name, CancellationToken ct = default);

    Task<StoredWorkflow?> GetAsync(string name, int version, CancellationToken ct = default);

    /// <summary>All versions of all workflows, ordered by name, then version.</summary>
    Task<IReadOnlyList<StoredWorkflow>> ListAsync(CancellationToken ct = default);

    /// <returns>False when that name and version already exist.</returns>
    Task<bool> TryAddAsync(StoredWorkflow workflow, CancellationToken ct = default);
}
