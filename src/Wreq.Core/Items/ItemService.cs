using System.Globalization;
using Wreq.Core.Common;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;

namespace Wreq.Core.Items;

public sealed class ItemService(
    IItemRepository items,
    IProjectRepository projects,
    IWorkflowRepository workflows,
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
        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        var now = clock.UtcNowMilliseconds();
        var item = new StoredItem(
            Guid.NewGuid(), pinned.Value!.Project.Key, type!.Name, path!, 1, 1, type.InitialStatus, fields!,
            now, SystemUser.Name, now, SystemUser.Name);
        await items.AddAsync(item, ct);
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
            UpdatedBy = SystemUser.Name,
        };

        // The path is not versioned, and an item in its initial status is still being written: both are overwritten.
        if (!fieldsChanged || existing.Status == type.InitialStatus)
        {
            return await items.UpdateAsync(updated, ct) ? updated : ConcurrentUpdate(id);
        }

        var next = updated with { Version = existing.Version + 1, Status = type.InitialStatus };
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
            UpdatedAtUtc = clock.UtcNowMilliseconds(),
            UpdatedBy = SystemUser.Name,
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

        var found = await items.ListAsync(new ItemQuery(pinned.Value.Project.Key, names, search.Path, conditions), ct);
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
