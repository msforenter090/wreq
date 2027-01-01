using System.Globalization;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Core.Items;

/// <param name="Path">Null for the root of the project, or in an update for the path it has.</param>
/// <param name="Fields">A value is a text, a <see cref="long"/> or null. Anything else is refused.</param>
public sealed record ItemContent(string? Path, IReadOnlyDictionary<string, object?>? Fields);

public interface IItemService
{
    /// <param name="conditions">Names and values, such as <c>type</c> and <c>REQ</c>. See <see cref="ItemQuery"/>.</param>
    Task<Result<IReadOnlyList<TypedItem>>> SearchAsync(
        string projectKey, IReadOnlyList<KeyValuePair<string, string>> conditions, CancellationToken ct);

    Task<Result<TypedItem>> GetAsync(string projectKey, string id, CancellationToken ct);

    /// <param name="type">The name of the type, or its prefix.</param>
    /// <param name="itemLinks">The ids of the items that the new one links to, by the name of the link type.</param>
    Task<Result<TypedItem>> CreateAsync(
        string projectKey,
        string? type,
        ItemContent content,
        IReadOnlyDictionary<string, IReadOnlyList<string?>?>? itemLinks,
        User author,
        CancellationToken ct);

    /// <summary>Replaces all fields of a draft, or moves a draft or an approved item to another path.</summary>
    Task<Result<TypedItem>> UpdateAsync(
        string projectKey, string id, int? revision, ItemContent content, User author, CancellationToken ct);

    Task<Result<TypedItem>> ChangeStatusAsync(
        string projectKey, string id, int? revision, string? status, User author, CancellationToken ct);

    /// <summary>Removes an obsolete item with its links. Nothing shows it any more, but it is kept in the database.</summary>
    Task<Result> RemoveAsync(string projectKey, string id, int? revision, User author, CancellationToken ct);

    Task<Result<IReadOnlyList<ItemVersion>>> ListVersionsAsync(string projectKey, string id, CancellationToken ct);

    Task<Result<TypedVersion>> GetVersionAsync(string projectKey, string id, string version, CancellationToken ct);

    Task<Result<IReadOnlyList<StatusChange>>> ListStatusChangesAsync(string projectKey, string id, CancellationToken ct);
}

public sealed class ItemService(ProjectLoader projects, IItemRepository items, ILinkRepository links, TimeProvider time)
    : IItemService
{
    public async Task<Result<IReadOnlyList<TypedItem>>> SearchAsync(
        string projectKey, IReadOnlyList<KeyValuePair<string, string>> conditions, CancellationToken ct)
    {
        var loaded = await projects.LoadAsync(projectKey, ct);
        if (!loaded.IsSuccess)
        {
            return loaded.Error;
        }

        var (project, workflow) = loaded.Value;
        var filter = ItemQuery.Read(conditions, workflow);
        if (!filter.IsSuccess)
        {
            return filter.Error;
        }

        var found = await items.SearchAsync(project.Id, filter.Value, ct);
        return found.Select(item => TypedItem.From(item, workflow)).ToList();
    }

    public async Task<Result<TypedItem>> GetAsync(string projectKey, string id, CancellationToken ct)
    {
        var loaded = await projects.LoadAsync(projectKey, ct);
        if (!loaded.IsSuccess)
        {
            return loaded.Error;
        }

        return await FindAsync(loaded.Value, id, ct) is { } item ? item : NotFound(projectKey, id);
    }

    public async Task<Result<TypedItem>> CreateAsync(
        string projectKey,
        string? type,
        ItemContent content,
        IReadOnlyDictionary<string, IReadOnlyList<string?>?>? itemLinks,
        User author,
        CancellationToken ct)
    {
        var loaded = await projects.LoadAsync(projectKey, ct);
        if (!loaded.IsSuccess)
        {
            return loaded.Error;
        }

        var (project, workflow) = loaded.Value;
        var problems = new Problems();
        var path = content.Path is null ? ItemPath.Root : ItemPath.Read(content.Path, "path", problems);
        var itemType = type is null ? null : workflow.FindItemType(type);
        if (itemType is null)
        {
            problems.Add("type", type is null ? "Required." : workflow.DescribeMissingType(type));
            return NotStored(problems);
        }

        var fields = FieldCheck.Read(content.Fields, itemType, problems);
        var newLinks = await NewItemLinks.ReadAsync(itemLinks, itemType, workflow, project.Id, links, problems, ct);
        if (problems.Any)
        {
            return NotStored(problems);
        }

        var added = new NewItem(
            project.Id,
            Guid.NewGuid(),
            itemType.Name,
            path!,
            ItemStatus.Draft,
            fields,
            newLinks,
            time.UtcNow(),
            author.Id);
        if (await items.AddAsync(added, ct) is not { } stored)
        {
            return newLinks.Count == 0 ? ProjectLoader.NotFound(projectKey) : LinkCheck.EndIsGone();
        }

        var by = UserRef.To(author);
        var version = new ItemVersion(1, added.Status, added.CreatedAtUtc, by);
        return new TypedItem(
            new Item(
                stored.Id,
                added.PublicId,
                added.Type,
                stored.Number,
                added.Path,
                Revision: 1,
                version,
                fields,
                added.CreatedAtUtc,
                by,
                added.CreatedAtUtc,
                by),
            itemType);
    }

    public async Task<Result<TypedItem>> UpdateAsync(
        string projectKey, string id, int? revision, ItemContent content, User author, CancellationToken ct)
    {
        var found = await GetAsync(projectKey, id, ct);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var (item, type) = found.Value;
        var problems = new Problems();
        CheckRevision(revision, problems);
        var path = content.Path is null ? item.Path : ItemPath.Read(content.Path, "path", problems);
        var fields = FieldCheck.Read(content.Fields, type, problems);
        if (problems.Any)
        {
            return NotStored(problems);
        }

        var hasNewFields = !FieldCheck.AreSame(fields, item.Fields);
        var isNoChange = !hasNewFields && path == item.Path;

        // This before the revision: who reads the item again and decides would only be refused once more.
        if (!isNoChange && !CanChange(item.Version.Status, hasNewFields))
        {
            return item.Version.Status == ItemStatus.Obsolete ? IsObsolete(found.Value) : IsNoDraft(found.Value);
        }

        if (item.Revision != revision)
        {
            return Stale(item, revision);
        }

        if (isNoChange)
        {
            return found;
        }

        var now = time.UtcNow();
        var by = UserRef.To(author);
        var update = new ItemUpdate(
            item.Id,
            item.Revision,
            path!,
            item.Version.Version,
            hasNewFields ? fields : null,
            now,
            author.Id);

        // The repository looks at the revision again while it writes, so everything that was read above still holds then.
        return await items.UpdateAsync(update, ct)
            ? new TypedItem(
                item with
                {
                    Path = update.Path,
                    Revision = item.Revision + 1,
                    Fields = fields,
                    UpdatedAtUtc = now,
                    UpdatedBy = by,
                },
                type)
            : ChangedMeanwhile();
    }

    public async Task<Result<TypedItem>> ChangeStatusAsync(
        string projectKey, string id, int? revision, string? status, User author, CancellationToken ct)
    {
        var loaded = await projects.LoadAsync(projectKey, ct);
        if (!loaded.IsSuccess)
        {
            return loaded.Error;
        }

        if (await FindAsync(loaded.Value, id, ct) is not { } found)
        {
            return NotFound(projectKey, id);
        }

        var (item, type) = found;
        var problems = new Problems();
        CheckRevision(revision, problems);
        if (string.IsNullOrWhiteSpace(status))
        {
            problems.Add("status", "Required.");
        }
        else if (!ItemStatus.All.Contains(status))
        {
            problems.Add("status", ItemStatus.DescribeMissing(status));
        }

        if (problems.Any)
        {
            return NotStored(problems);
        }

        if (item.Version.Status == ItemStatus.Obsolete && status != ItemStatus.Obsolete)
        {
            return IsObsolete(found);
        }

        if (item.Revision != revision)
        {
            return Stale(item, revision);
        }

        if (item.Version.Status == status)
        {
            return found;
        }

        // Who does it does not count yet, because users have no roles.
        var next = loaded.Value.Workflow.Flow.NextOf(item.Version.Status);
        if (!next.Contains(status))
        {
            return NoSuchStep(found, next);
        }

        var now = time.UtcNow();
        var by = UserRef.To(author);
        ItemVersion version;
        bool isStored;
        if (item.Version.Status == ItemStatus.Approved && status == ItemStatus.Draft)
        {
            // What was approved stays as it is, also its status.
            version = new ItemVersion(item.Version.Version + 1, status, now, by);
            isStored = await items.StartVersionAsync(
                new NewItemVersion(item.Id, item.Revision, version.Version, item.Fields, now, author.Id), ct);
        }
        else
        {
            version = item.Version with { Status = status! };
            isStored = await items.ChangeStatusAsync(
                new ItemStatusUpdate(
                    item.Id, item.Revision, version.Version, item.Version.Status, version.Status, now, author.Id),
                ct);
        }

        return isStored
            ? new TypedItem(
                item with { Revision = item.Revision + 1, Version = version, UpdatedAtUtc = now, UpdatedBy = by }, type)
            : ChangedMeanwhile();
    }

    public async Task<Result> RemoveAsync(string projectKey, string id, int? revision, User author, CancellationToken ct)
    {
        var loaded = await projects.LoadAsync(projectKey, ct);
        if (!loaded.IsSuccess)
        {
            return loaded.Error;
        }

        if (await FindAsync(loaded.Value, id, ct) is not { } found)
        {
            return NotFound(projectKey, id);
        }

        var item = found.Item;
        var problems = new Problems();
        CheckRevision(revision, problems);
        if (problems.Any)
        {
            return problems.ToError("item.invalid", "The item was not removed.");
        }

        if (item.Revision != revision)
        {
            return Stale(item, revision);
        }

        if (item.Version.Status != ItemStatus.Obsolete)
        {
            return NotObsolete(found);
        }

        var workflow = loaded.Value.Workflow;
        var required = workflow.LinkTypes.Where(link => link.IsRequired).Select(link => link.Name);
        var removal = await items.RemoveAsync(
            new RemovedItem(item.Id, item.Revision, [.. required], time.UtcNow(), author.Id), ct);
        return removal switch
        {
            { IsRemoved: true } => Result.Success,
            { NeededBy: [] } => ChangedMeanwhile(),
            _ => Needed(
                found, [.. removal.NeededBy.Select(other => workflow.FindItemType(other.Type)!.NumberOf(other.Number))]),
        };
    }

    public async Task<Result<IReadOnlyList<ItemVersion>>> ListVersionsAsync(string projectKey, string id, CancellationToken ct)
    {
        var found = await GetAsync(projectKey, id, ct);
        return found.IsSuccess ? (await items.ListVersionsAsync(found.Value.Item.Id, ct)).ToList() : found.Error;
    }

    public async Task<Result<TypedVersion>> GetVersionAsync(string projectKey, string id, string version, CancellationToken ct)
    {
        var found = await GetAsync(projectKey, id, ct);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        return int.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && await items.FindVersionAsync(found.Value.Item.Id, number, ct) is { } stored
            ? new TypedVersion(stored.Version, stored.Fields, found.Value.Type)
            : VersionNotFound(found.Value, version);
    }

    public async Task<Result<IReadOnlyList<StatusChange>>> ListStatusChangesAsync(
        string projectKey, string id, CancellationToken ct)
    {
        var found = await GetAsync(projectKey, id, ct);
        return found.IsSuccess ? (await items.ListStatusChangesAsync(found.Value.Item.Id, ct)).ToList() : found.Error;
    }

    internal static Error NotFound(string projectKey, string id) =>
        new(ErrorKind.NotFound, "item.notFound", $"There is no item '{id}' in the project '{projectKey}'.");

    internal static Error VersionNotFound(TypedItem item, string version) => new(
        ErrorKind.NotFound,
        "item.versionNotFound",
        $"{item.Number} has no version {version}. Its current version is {item.Item.Version.Version}.");

    private async Task<TypedItem?> FindAsync(LoadedProject loaded, string id, CancellationToken ct) =>
        Guid.TryParse(id, out var publicId) && await items.FindAsync(loaded.Project.Id, publicId, ct) is { } item
            ? TypedItem.From(item, loaded.Workflow)
            : null;

    // In review, nothing changes, so that everybody reads the same. What was approved are the fields, and not the path.
    private static bool CanChange(string status, bool hasNewFields) =>
        status == ItemStatus.Draft || (status == ItemStatus.Approved && !hasNewFields);

    private static void CheckRevision(int? revision, Problems problems)
    {
        if (revision is null)
        {
            problems.Add("revision", "Required. It is the revision of the item that this change is based on.");
        }
    }

    private static Error NotStored(Problems problems) => problems.ToError("item.invalid", "The item was not stored.");

    private static Error NotObsolete(TypedItem item) => new(
        ErrorKind.Conflict,
        "item.notObsolete",
        $"{item.Number} has the status '{item.Item.Version.Status}'. Only an item that is {ItemStatus.Obsolete} can be removed.");

    private static Error IsObsolete(TypedItem item) => new(
        ErrorKind.Conflict,
        "item.obsolete",
        $"{item.Number} is {ItemStatus.Obsolete}, so it cannot be changed any more. It can only be removed.");

    private static Error IsNoDraft(TypedItem item) => new(
        ErrorKind.Conflict,
        "item.notDraft",
        $"{item.Number} has the status '{item.Item.Version.Status}', and only a {ItemStatus.Draft} can be edited.");

    /// <param name="next">At least one, because the workflow file is refused when an item can get stuck.</param>
    private static Error NoSuchStep(TypedItem item, IReadOnlyList<string> next) => new(
        ErrorKind.Conflict,
        "item.noSuchStep",
        $"{item.Number} has the status '{item.Item.Version.Status}'. From there it can only become {string.Join(" or ", next)}.");

    private static Error Needed(TypedItem item, IReadOnlyList<string> others) => new(
        ErrorKind.Conflict,
        "item.needed",
        $"{item.Number} has to stay, because {string.Join(", ", others)} "
        + (others.Count == 1 ? "needs its link to it. Link it" : "need their links to it. Link them")
        + $" to another item first, or remove {(others.Count == 1 ? "it" : "them")} too.");

    private static Error Stale(Item item, int? revision) => new(
        ErrorKind.Conflict,
        "item.staleRevision",
        $"The item is at revision {item.Revision}, and this change is based on revision {revision}. Read it again, then decide.");

    private static Error ChangedMeanwhile() => new(
        ErrorKind.Conflict,
        "item.concurrentUpdate",
        "The item was changed at the same moment. Read it again, then decide.");
}
