using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;

namespace Wreq.Core.Seeding;

public interface ISeedRepository
{
    /// <summary>Stores a project with all its items and links, or nothing.</summary>
    /// <returns>
    /// False when nothing was stored, because the project has changed since it was read: it was created or deleted, or has items.
    /// </returns>
    Task<bool> AddAsync(SeededProject seed, CancellationToken ct);

    /// <summary>All items and links of a project as they are at one moment, in the order in which they were made.</summary>
    /// <returns>Null when the project does not exist any more.</returns>
    Task<ProjectContent?> ReadAsync(int projectId, CancellationToken ct);
}

public sealed record ProjectContent(IReadOnlyList<Item> Items, IReadOnlyList<Link> Links);

/// <param name="Project">Also says when, and by whom, everything in it is created.</param>
/// <param name="ExistingId">The empty project that is filled. Null when there is none yet.</param>
public sealed record SeededProject(
    NewProject Project, int? ExistingId, IReadOnlyList<SeededItem> Items, IReadOnlyList<SeededLink> Links);

/// <param name="Status">When it is not the initial one, the item has already left that.</param>
public sealed record SeededItem(
    Guid PublicId,
    string Type,
    int Number,
    string Path,
    string InitialStatus,
    string Status,
    IReadOnlyDictionary<string, FieldValue> Fields);

/// <param name="From">The position in the list of the items.</param>
public sealed record SeededLink(Guid PublicId, string Type, int From, int To);
