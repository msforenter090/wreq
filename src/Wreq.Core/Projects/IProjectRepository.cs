namespace Wreq.Core.Projects;

/// <summary>Data provider for projects.</summary>
public interface IProjectRepository
{
    Task<StoredProject?> GetAsync(string key, CancellationToken ct = default);

    /// <summary>All projects, ordered by key.</summary>
    Task<IReadOnlyList<StoredProject>> ListAsync(CancellationToken ct = default);

    Task<bool> ExistsAsync(string key, CancellationToken ct = default);

    /// <returns>False when the key is already taken. The referenced workflow version must exist.</returns>
    Task<bool> TryAddAsync(StoredProject project, CancellationToken ct = default);

    /// <summary>Deletes the project with its items, their versions and links, removed links included: everything or nothing.</summary>
    /// <returns>False when the project does not exist.</returns>
    Task<bool> DeleteAsync(string key, CancellationToken ct = default);
}
