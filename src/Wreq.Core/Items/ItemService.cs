using System.Globalization;
using Wreq.Core.Common;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Core.Items;

public sealed class ItemService(
    IItemRepository items,
    IProjectRepository projects,
    IWorkflowRepository workflows,
    ICurrentUser user,
    TimeProvider clock) : IItemService
{
    public async Task<Result<StoredItem>> CreateAsync(string projectKey, CreateItem request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var pinned = await PinnedWorkflow.LoadAsync(projects, workflows, projectKey, ct);
        if (!pinned.IsSuccess)
        {
            return pinned.Error!;
        }

        var errors = new List<ValidationError>();
        var type = string.IsNullOrWhiteSpace(request.Type) ? null : pinned.Value!.FindItemType(request.Type);
        if (type is null)
        {
            errors.Add(new("type", string.IsNullOrWhiteSpace(request.Type)
                ? "Required."
                : $"Unknown item type or prefix '{request.Type}'."));
        }

        var path = ParsePath(request.Path, ItemPath.Root, errors);
        var fields = type is null ? null : ItemFieldValidator.Validate(type, request.Fields, errors);
        var targets = type is null ? [] : await FindTargetsAsync(projectKey, type, pinned.Value!.Workflow, request.Links, errors, ct);
        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        var now = clock.UtcNowMilliseconds();
        var item = new StoredItem(
            Guid.NewGuid(), pinned.Value!.Project.Key, type!.Name, path!, 1, 1, type.InitialStatus, fields!,
            now, user.User, now, user.User);
        var links = targets.Select(t => new NewLink(
            Guid.NewGuid(), item.ProjectKey, t.LinkType, item.Id, t.Target.Id, t.Target.CurrentVersion, now, user.User)).ToList();
        await items.AddAsync(item, links, ct);
        return item;
    }

    public async Task<Result<StoredItem>> GetAsync(string projectKey, Guid id, CancellationToken ct = default)
    {
        var item = await items.GetAsync(projectKey, id, ct);
        return item is null ? ItemNotFound(projectKey, id) : item;
    }

    public async Task<Result<StoredItem>> UpdateAsync(string projectKey, Guid id, UpdateItem request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var found = await FindWithTypeAsync(projectKey, id, ct);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        var (existing, type) = found.Value;
        if (IsStale(request.Revision, existing))
        {
            return StaleRevision(request.Revision, existing);
        }

        var errors = new List<ValidationError>();
        RequireRevision(request.Revision, errors);
        var path = ParsePath(request.Path, existing.Path, errors);
        var fields = ItemFieldValidator.Validate(type, request.Fields, errors);
        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        var fieldsChanged = !SameFields(existing.Fields, fields);
        if (!fieldsChanged && path == existing.Path)
        {
            return existing;
        }

        var updated = existing with
        {
            Revision = existing.Revision + 1,
            Path = path!,
            Fields = fields,
            UpdatedAtUtc = clock.UtcNowMilliseconds(),
            UpdatedBy = user.User,
        };

        // The path is not versioned, and a version that never left its initial status is still being written: both are overwritten.
        if (!fieldsChanged || !existing.LeftInitialStatus)
        {
            return await items.UpdateAsync(updated, ct) ? updated : ConcurrentUpdate(id);
        }

        var next = updated with { Version = existing.Version + 1, Status = type.InitialStatus, LeftInitialStatus = false };
        return await items.AddVersionAsync(next, ct) ? next : ConcurrentUpdate(id);
    }

    public async Task<Result<StoredItem>> SetStatusAsync(string projectKey, Guid id, int? revision, string status, CancellationToken ct = default)
    {
        var found = await FindWithTypeAsync(projectKey, id, ct);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        var (existing, type) = found.Value;
        if (IsStale(revision, existing))
        {
            return StaleRevision(revision, existing);
        }

        var errors = new List<ValidationError>();
        RequireRevision(revision, errors);
        if (!type.Statuses.Contains(status))
        {
            errors.Add(new("status", string.IsNullOrWhiteSpace(status)
                ? "Required."
                : $"Must be one of: {string.Join(", ", type.Statuses)}."));
        }

        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        if (status == existing.Status)
        {
            return existing;
        }

        var updated = existing with
        {
            Revision = existing.Revision + 1,
            Status = status,
            LeftInitialStatus = true, // the old or the new status is another one than the initial, as they differ
            UpdatedAtUtc = clock.UtcNowMilliseconds(),
            UpdatedBy = user.User,
        };
        return await items.SetStatusAsync(updated, ct) ? updated : ConcurrentUpdate(id);
    }

    public async Task<Result<IReadOnlyList<ItemVersionSummary>>> ListVersionsAsync(string projectKey, Guid id, CancellationToken ct = default)
    {
        var versions = await items.ListVersionsAsync(projectKey, id, ct);
        return versions.Count == 0 ? ItemNotFound(projectKey, id) : Result<IReadOnlyList<ItemVersionSummary>>.Success(versions);
    }

    public async Task<Result<ItemVersionDetails>> GetVersionAsync(string projectKey, Guid id, int version, CancellationToken ct = default)
    {
        var found = await items.GetVersionAsync(projectKey, id, version, ct);
        return found is null
            ? Error.NotFound("item.versionNotFound", $"Version {version} of item {id} does not exist in project '{projectKey}'.")
            : found;
    }

    public async Task<Result<IReadOnlyList<StoredItem>>> ListAsync(string projectKey, ItemSearch search, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(search);

        var pinned = await PinnedWorkflow.LoadAsync(projects, workflows, projectKey, ct);
        if (!pinned.IsSuccess)
        {
            return pinned.Error!;
        }

        var errors = new List<ValidationError>();
        IEnumerable<ItemTypeDefinition> types = pinned.Value!.Workflow.ItemTypes;
        if (search.Type is not null)
        {
            var type = pinned.Value.FindItemType(search.Type);
            if (type is null)
            {
                errors.Add(new("type", $"Unknown item type or prefix '{search.Type}'."));
            }

            types = types.Where(t => t == type);
        }

        if (search.Kind is { } kind)
        {
            types = types.Where(t => t.Kind == kind);
        }

        if (search.Status is { } status)
        {
            if (!pinned.Value.Workflow.ItemTypes.Any(t => t.Statuses.Contains(status)))
            {
                errors.Add(new("status", $"No item type has the status '{status}'."));
            }

            types = types.Where(t => t.Statuses.Contains(status));
        }

        var words = search.Text?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words is [])
        {
            errors.Add(new("q", "Give at least one word."));
        }
        else if (search.Text?.Length > ItemSearch.MaxTextLength)
        {
            errors.Add(new("q", $"Must be at most {ItemSearch.MaxTextLength} characters."));
        }

        var conditions = new List<FieldCondition>();
        var prefix = search.Fields.Count > 0 ? search.Fields[0].Prefix : FieldFilter.AnyType;
        if (prefix != FieldFilter.AnyType)
        {
            var byPrefix = pinned.Value.Workflow.ItemTypes.FirstOrDefault(t => t.Prefix == prefix);
            if (byPrefix is null)
            {
                errors.Add(new(search.Fields[0].Key, $"No item type has the prefix '{prefix}'."));
            }

            types = types.Where(t => t == byPrefix);
        }

        foreach (var filter in search.Fields)
        {
            var condition = ResolveCondition(filter, pinned.Value.Workflow, errors);
            if (condition is not null)
            {
                conditions.Add(condition);
                types = types.Where(t => t.Fields.Any(f => f.Name == filter.Field && f.Type != FieldType.Markdown));
            }
        }

        if (errors.Count > 0)
        {
            return Error.Validation("items.invalidQuery", "The search is not valid.", errors);
        }

        var names = types.Select(t => t.Name).ToList();
        if (names.Count == 0)
        {
            return Result<IReadOnlyList<StoredItem>>.Success([]); // The conditions exclude every type: nothing to look up.
        }

        var found = await items.ListAsync(
            new ItemQuery(pinned.Value.Project.Key, names, search.Path, conditions, words, search.Status, search.Ids), ct);
        return Result<IReadOnlyList<StoredItem>>.Success(found);
    }

    // Checks the field exists (on the prefix's type, or on any type for *) and can be filtered: markdown fields cannot.
    private static FieldCondition? ResolveCondition(FieldFilter filter, WorkflowDefinition workflow, List<ValidationError> errors)
    {
        var candidates = filter.Prefix == FieldFilter.AnyType
            ? workflow.ItemTypes
            : workflow.ItemTypes.Where(t => t.Prefix == filter.Prefix).ToList();
        if (candidates.Count == 0)
        {
            return null; // Unknown prefix: already reported.
        }

        var declared = candidates.SelectMany(t => t.Fields).Where(f => f.Name == filter.Field).ToList();
        if (declared.Count == 0)
        {
            errors.Add(new(filter.Key, filter.Prefix == FieldFilter.AnyType
                ? $"No item type has a field '{filter.Field}'."
                : $"Item type '{candidates[0].Name}' has no field '{filter.Field}'."));
            return null;
        }

        var filterable = declared.Where(f => f.Type != FieldType.Markdown).ToList();
        if (filterable.Count == 0)
        {
            errors.Add(new(filter.Key, "Markdown fields cannot be filtered."));
            return null;
        }

        var isNumber = long.TryParse(filter.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number);
        if (!isNumber && filterable.All(f => f.Type == FieldType.Integer))
        {
            errors.Add(new(filter.Key, "Must be a whole number."));
            return null;
        }

        return new FieldCondition(filter.Field, filter.Value, isNumber ? number : null);
    }

    private async Task<Result<(StoredItem Item, ItemTypeDefinition Type)>> FindWithTypeAsync(string projectKey, Guid id, CancellationToken ct)
    {
        var pinned = await PinnedWorkflow.LoadAsync(projects, workflows, projectKey, ct);
        if (!pinned.IsSuccess)
        {
            return pinned.Error!;
        }

        var item = await items.GetAsync(projectKey, id, ct);
        if (item is null)
        {
            return ItemNotFound(projectKey, id);
        }

        var type = pinned.Value!.Workflow.FindItemType(item.Type)
            ?? throw new InvalidOperationException($"Item {id} has type '{item.Type}', which its project's workflow does not declare.");
        return (item, type);
    }

    private static bool SameFields(IReadOnlyDictionary<string, FieldValue> a, IReadOnlyDictionary<string, FieldValue> b) =>
        a.Count == b.Count && a.All(f => b.TryGetValue(f.Key, out var other) && f.Value == other);

    // Checks the links given for a new item against the workflow, and looks up all their targets with one query.
    private async Task<List<(string LinkType, LinkEnd Target)>> FindTargetsAsync(
        string projectKey,
        ItemTypeDefinition type,
        WorkflowDefinition workflow,
        IReadOnlyDictionary<string, IReadOnlyList<Guid>>? links,
        List<ValidationError> errors,
        CancellationToken ct)
    {
        links ??= new Dictionary<string, IReadOnlyList<Guid>>();
        foreach (var missing in workflow.LinkTypes.Where(l =>
            l.Required && l.From == type.Name && (!links.TryGetValue(l.Name, out var ids) || ids.Count == 0)))
        {
            errors.Add(new($"links.{missing.Name}", $"Required: link the {type.Name} to at least one {missing.To}."));
        }

        var wanted = new List<(LinkTypeDefinition LinkType, Guid Id, string Path)>();
        foreach (var (name, ids) in links)
        {
            var linkType = workflow.FindLinkType(name);
            if (linkType is null)
            {
                errors.Add(new($"links.{name}", $"Unknown link type '{name}'."));
                continue;
            }

            if (linkType.From != type.Name)
            {
                errors.Add(new($"links.{name}", $"A '{name}' link goes from {linkType.From}, not {type.Name}."));
                continue;
            }

            for (var i = 0; i < ids.Count; i++)
            {
                var path = $"links.{name}[{i}]";
                if (wanted.Exists(w => w.LinkType == linkType && w.Id == ids[i]))
                {
                    errors.Add(new(path, $"Item {ids[i]} is listed twice."));
                }
                else
                {
                    wanted.Add((linkType, ids[i], path));
                }
            }
        }

        if (wanted.Count == 0)
        {
            return [];
        }

        var ends = (await items.GetLinkEndsAsync(projectKey, [.. wanted.Select(w => w.Id).Distinct()], ct)).ToDictionary(e => e.Id);
        var targets = new List<(string, LinkEnd)>();
        foreach (var (linkType, id, path) in wanted)
        {
            if (!ends.TryGetValue(id, out var end))
            {
                errors.Add(new(path, $"Item {id} does not exist in project '{projectKey}'."));
            }
            else if (end.Type != linkType.To)
            {
                errors.Add(new(path, $"A '{linkType.Name}' link goes to {linkType.To}, not {end.Type}."));
            }
            else
            {
                targets.Add((linkType.Name, end));
            }
        }

        return targets;
    }

    private static ItemPath? ParsePath(string? text, ItemPath fallback, List<ValidationError> errors)
    {
        if (text is null)
        {
            return fallback;
        }

        var parsed = ItemPath.Parse(text);
        if (!parsed.IsSuccess)
        {
            errors.AddRange(parsed.Error!.Details!);
            return null;
        }

        return parsed.Value;
    }

    private static Error Invalid(List<ValidationError> errors) => Error.Validation("item.invalid", "The item is not valid.", errors);

    private static bool IsStale(int? revision, StoredItem item) => revision is not null && revision != item.Revision;

    private static void RequireRevision(int? revision, List<ValidationError> errors)
    {
        if (revision is null)
        {
            errors.Add(new("revision", "Required."));
        }
    }

    private static Error StaleRevision(int? revision, StoredItem item) => Error.Conflict(
        "item.staleRevision",
        $"The change is based on revision {revision}, but item {item.Id} is at revision {item.Revision}. Read it again and retry.");

    private static Error ConcurrentUpdate(Guid id) =>
        Error.Conflict("item.concurrentUpdate", $"Item {id} was changed by another request. Read it again and retry.");

    private static Error ItemNotFound(string projectKey, Guid id) =>
        Error.NotFound("item.notFound", $"Item {id} does not exist in project '{projectKey}'.");
}
