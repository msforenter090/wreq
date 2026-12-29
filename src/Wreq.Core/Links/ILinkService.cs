using Wreq.Core.Common;

namespace Wreq.Core.Links;

public interface ILinkService
{
    /// <summary>Links two items of the project, after checking the link type and the item types against the project's workflow.</summary>
    Task<Result<Link>> CreateAsync(string projectKey, CreateLink request, CancellationToken ct = default);

    Task<Result<Link>> GetAsync(string projectKey, Guid id, CancellationToken ct = default);

    Task<Result<IReadOnlyList<Link>>> ListAsync(string projectKey, Guid? item, string? type, bool? suspect, CancellationToken ct = default);

    /// <summary>
    /// Marks the link reviewed against the current version of its target, so it is no longer suspect. A conflict when that
    /// is not <paramref name="version"/>, or while the target is in its type's initial status and can still be overwritten.
    /// </summary>
    Task<Result<Link>> ReviewAsync(string projectKey, Guid id, int? version, CancellationToken ct = default);

    /// <summary>Removes a link. A conflict when the workflow requires the link type and this is the item's last link of it.</summary>
    Task<Result<bool>> RemoveAsync(string projectKey, Guid id, CancellationToken ct = default);
}
