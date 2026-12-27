using Wreq.Core.Common;
using Wreq.Core.Workflows;

namespace Wreq.Core.Projects;

public interface IProjectService
{
    /// <summary>Creates a project pinned to one workflow version (the latest when no version is given). The pin never changes.</summary>
    Task<Result<ProjectSummary>> CreateAsync(CreateProject request, CancellationToken ct = default);

    Task<IReadOnlyList<ProjectSummary>> ListAsync(CancellationToken ct = default);

    Task<Result<ProjectSummary>> GetAsync(string key, CancellationToken ct = default);

    /// <summary>The workflow version the project is pinned to, parsed.</summary>
    Task<Result<WorkflowDetails>> GetWorkflowAsync(string key, CancellationToken ct = default);
}
