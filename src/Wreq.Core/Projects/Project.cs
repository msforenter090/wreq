using System.Text.RegularExpressions;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Core.Projects;

/// <param name="Id">The key in the database. It never leaves the server.</param>
/// <param name="Workflow">The version of the workflow that the project is pinned to. It only changes when somebody says so.</param>
public sealed partial record Project(
    int Id, string Key, string Name, WorkflowVersion Workflow, DateTime CreatedAtUtc, UserRef CreatedBy)
{
    public const int MaxNameLength = 200;

    public static bool IsKey(string key) => KeyPattern().IsMatch(key);

    [GeneratedRegex(@"\A[A-Z][A-Z0-9]{1,9}\z")]
    private static partial Regex KeyPattern();
}

public sealed record NewProject(string Key, string Name, int WorkflowId, DateTime CreatedAtUtc, int CreatedById);

public interface IProjectRepository
{
    /// <summary>All projects, ordered by key.</summary>
    Task<IReadOnlyList<Project>> ListAsync(CancellationToken ct);

    Task<Project?> FindAsync(string key, CancellationToken ct);

    /// <returns>The id in the database, or null when another project has the key.</returns>
    Task<int?> AddAsync(NewProject project, CancellationToken ct);

    /// <param name="fromId">The workflow that the project had when the change was checked.</param>
    /// <returns>False when the project has another one by now, or is gone.</returns>
    Task<bool> ChangeWorkflowAsync(int projectId, int fromId, int toId, CancellationToken ct);

    /// <summary>Deletes a project with everything in it, or nothing if something fails.</summary>
    /// <returns>False when there is no such project.</returns>
    Task<bool> DeleteAsync(string key, CancellationToken ct);
}
