using System.Globalization;
using Wreq.Core.Common;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;

namespace Wreq.Core.Seeding;

public sealed class SeedService(
    IProjectService projects,
    IItemService items,
    ILinkService links) : ISeedService
{
    public async Task<Result<SeedResult>> SeedAsync(SeedDefinition seed, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(seed);

        var (workflowName, workflowVersion) = (seed.Workflow.Name, seed.Workflow.Version);

        // 1. The project: create it, or fill an existing one that is empty and pinned to the same workflow.
        var project = await projects.GetAsync(seed.Project.Key, ct);
        var projectCreated = false;
        if (project.IsSuccess)
        {
            var existing = project.Value!;
            if (existing.WorkflowName != workflowName || (workflowVersion is { } v && existing.WorkflowVersion != v))
            {
                return Error.Conflict("seed.projectExists",
                    $"Project '{existing.Key}' already exists, pinned to workflow '{existing.WorkflowName}' version {existing.WorkflowVersion}, " +
                    $"not to the seed's workflow '{workflowName}'{(workflowVersion is { } w ? $" version {w}" : "")}.");
            }

            var conflict = await CheckEmptyAsync(existing.Key, ct);
            if (conflict is not null)
            {
                return conflict;
            }
        }
        else if (project.Error!.Kind == ErrorKind.NotFound)
        {
            project = await projects.CreateAsync(new CreateProject(seed.Project.Key, seed.Project.Name, workflowName, workflowVersion), ct);
            if (!project.IsSuccess)
            {
                return Within("project", project.Error!);
            }

            projectCreated = true;
        }
        else
        {
            return Within("project", project.Error!);
        }

        var key = project.Value!.Key;
        var types = await projects.GetItemTypesAsync(key, null, ct);
        if (!types.IsSuccess)
        {
            return types.Error!;
        }

        // 2. The items, remembering the id each seed id got.
        var created = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var item in seed.Items)
        {
            var type = types.Value!.FirstOrDefault(t => t.Name == item.Type || t.Prefix == item.Type);
            var result = await items.CreateAsync(key, new CreateItem(item.Type, item.Path, Values(type, item.Fields)), ct);
            if (!result.IsSuccess)
            {
                return Within($"items.{item.Id}", result.Error!);
            }

            created.Add(item.Id, result.Value!.Id);
        }

        // 3. The links between them.
        for (var i = 0; i < seed.Links.Count; i++)
        {
            var link = seed.Links[i];
            var result = await links.CreateAsync(key, new CreateLink(link.Type, created[link.From], created[link.To]), ct);
            if (!result.IsSuccess)
            {
                return Within($"links[{i}]", result.Error!);
            }
        }

        var pinned = project.Value!;
        return new SeedResult(key, pinned.WorkflowName, pinned.WorkflowVersion, projectCreated, seed.Items.Count, seed.Links.Count);
    }

    private async Task<Error?> CheckEmptyAsync(string key, CancellationToken ct)
    {
        var existingItems = await items.ListAsync(key, ItemSearch.All, ct);
        if (!existingItems.IsSuccess)
        {
            return existingItems.Error!;
        }

        var existingLinks = await links.ListAsync(key, null, null, ct);
        if (!existingLinks.IsSuccess)
        {
            return existingLinks.Error!;
        }

        return existingItems.Value!.Count == 0 && existingLinks.Value!.Count == 0
            ? null
            : Error.Conflict("seed.projectNotEmpty",
                $"Project '{key}' already has {existingItems.Value!.Count} items and {existingLinks.Value!.Count} links; a seed only fills an empty project.");
    }

    /// <summary>
    /// YAML gives every scalar as a string. Integer fields get a whole number when the text is one,
    /// the same value the API gets from a JSON number; anything else is left for the item service to reject.
    /// </summary>
    private static Dictionary<string, object?> Values(ItemTypeDefinition? type, IReadOnlyDictionary<string, object?> fields)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (name, value) in fields)
        {
            var isInteger = type?.Fields.Any(f => f.Name == name && f.Type == FieldType.Integer) == true;
            values.Add(name, isInteger && value is string text && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
                ? number
                : value);
        }

        return values;
    }

    /// <summary>Puts a service's error in the context of the seed file: <c>items.REQ-1.fields.title</c>.</summary>
    private static Error Within(string path, Error error) => error with
    {
        Message = $"{path}: {error.Message}",
        Details = error.Details?.Select(d => d with { Path = $"{path}.{d.Path}" }).ToList(),
    };
}
