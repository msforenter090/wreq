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
            Guid.NewGuid(), pinned.Value!.Project.Key, type!.Name, path!, 1, type.InitialStatus, fields!,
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

        var pinned = await PinnedWorkflow.LoadAsync(projects, workflows, projectKey, ct);
        if (!pinned.IsSuccess)
        {
            return pinned.Error!;
        }

        var existing = await items.GetAsync(projectKey, id, ct);
        if (existing is null)
        {
            return ItemNotFound(projectKey, id);
        }

        var type = pinned.Value!.Workflow.FindItemType(existing.Type)
            ?? throw new InvalidOperationException($"Item {id} has type '{existing.Type}', which its project's workflow does not declare.");
        var errors = new List<ValidationError>();
        var path = ParsePath(request.Path, existing.Path, errors);
        var fields = ItemFieldValidator.Validate(type, request.Fields, errors);
        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        var updated = existing with
        {
            Path = path!,
            Fields = fields,
            UpdatedAtUtc = clock.UtcNowMilliseconds(),
            UpdatedBy = SystemUser.Name,
        };
        if (!await items.UpdateAsync(updated, ct))
        {
            return ItemNotFound(projectKey, id);
        }

        return updated;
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

    private static Error ItemNotFound(string projectKey, Guid id) =>
        Error.NotFound("item.notFound", $"Item {id} does not exist in project '{projectKey}'.");
}
