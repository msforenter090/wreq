using Wreq.Core.Links;
using Wreq.Core.Projects;

namespace Wreq.Core.Items;

/// <summary>An item with what has to be known to understand it.</summary>
/// <param name="Older">The version that was asked for, when it is not the current one.</param>
/// <param name="Links">All links of the item, in both directions.</param>
/// <param name="Parts">
/// The items that cannot exist without this one, because the workflow requires their link to it, such as the acceptance criteria of a
/// requirement. Empty for an older version: they belong to the current one.
/// </param>
public sealed record ItemInFull(
    TypedItem Item, TypedVersion? Older, IReadOnlyList<TypedLink> Links, IReadOnlyList<TypedItem> Parts);

/// <param name="Count">The items at exactly this path, without those below it.</param>
public sealed record PathCount(string Path, int Count);

/// <summary>Reads what belongs together at once, for somebody who wants to understand a project and not to change it.</summary>
public interface IItemReader
{
    /// <param name="idOrNumber">The id, or the number that people use, such as <c>REQ-42</c>.</param>
    /// <param name="version">Null for the current one.</param>
    Task<Result<ItemInFull>> ReadAsync(string projectKey, string idOrNumber, int? version, CancellationToken ct);

    /// <summary>The paths that have items, in alphabetical order.</summary>
    Task<Result<IReadOnlyList<PathCount>>> ListPathsAsync(string projectKey, CancellationToken ct);
}

public sealed class ItemReader(ProjectLoader projects, IItemRepository items, ILinkRepository links) : IItemReader
{
    public async Task<Result<ItemInFull>> ReadAsync(string projectKey, string idOrNumber, int? version, CancellationToken ct)
    {
        var loaded = await projects.LoadAsync(projectKey, ct);
        if (!loaded.IsSuccess)
        {
            return loaded.Error;
        }

        var (project, workflow) = loaded.Value;
        var found = Guid.TryParse(idOrNumber, out var publicId) ? await items.FindAsync(project.Id, publicId, ct)
            : ItemQuery.ReadItemNumber(idOrNumber, workflow) is { } number ? await items.FindByNumberAsync(project.Id, number, ct)
            : null;
        if (found is null)
        {
            return ItemService.NotFound(projectKey, idOrNumber);
        }

        var item = TypedItem.From(found, workflow);
        TypedVersion? older = null;
        if (version is { } wanted && wanted != found.Version.Version)
        {
            if (await items.FindVersionAsync(found.Id, wanted, ct) is not { } stored)
            {
                return ItemService.VersionNotFound(item, $"{wanted}");
            }

            older = new TypedVersion(stored.Version, stored.Fields, item.Type);
        }

        var itemLinks = (await links.ListAsync(project.Id, null, found.Id, ct)).Select(link => TypedLink.From(link, workflow)).ToList();
        var parts = older is null
            ? itemLinks.Where(link => link.Type.IsRequired && link.Link.To.ItemId == found.Id).Select(link => link.Link.From.ItemId)
            : [];
        return new ItemInFull(item, older, itemLinks, await ListAsync([.. parts.Distinct()]));

        async Task<IReadOnlyList<TypedItem>> ListAsync(IReadOnlyCollection<int> itemIds) => itemIds.Count == 0
            ? []
            : [.. (await items.ListAsync(project.Id, itemIds, ct)).Select(part => TypedItem.From(part, workflow))];
    }

    public async Task<Result<IReadOnlyList<PathCount>>> ListPathsAsync(string projectKey, CancellationToken ct)
    {
        var loaded = await projects.LoadAsync(projectKey, ct);
        return loaded.IsSuccess ? (await items.CountByPathAsync(loaded.Value.Project.Id, ct)).ToList() : loaded.Error;
    }
}
