using Wreq.Core.Workflows;

namespace Wreq.Core.Links;

/// <summary>Checks the links that are given together with a new item.</summary>
public static class NewItemLinks
{
    /// <param name="given">The ids of the targets, by the name of the link type.</param>
    public static async Task<IReadOnlyList<NewItemLink>> ReadAsync(
        IReadOnlyDictionary<string, IReadOnlyList<string?>?>? given,
        ItemType itemType,
        WorkflowDefinition workflow,
        int projectId,
        ILinkRepository links,
        Problems problems,
        CancellationToken ct)
    {
        given ??= new Dictionary<string, IReadOnlyList<string?>?>();
        foreach (var required in workflow.LinkTypes.Where(type => type.IsRequired && type.From == itemType.Name))
        {
            if (given.GetValueOrDefault(required.Name) is not { Count: > 0 })
            {
                problems.Add(PlaceOf(required.Name), $"Required. The item type '{itemType.Name}' needs at least one link to an item of the type '{required.To}'.");
            }
        }

        var ids = given.Values.SelectMany(targets => targets ?? []).Select(ToId).OfType<Guid>().ToHashSet();
        var ends = ids.Count == 0
            ? []
            : (await links.FindEndsAsync(projectId, ids, ct)).ToDictionary(end => end.PublicId);

        var read = new List<NewItemLink>();
        foreach (var (name, targets) in given)
        {
            if (workflow.FindLinkType(name) is not { } type)
            {
                problems.Add(PlaceOf(name), workflow.DescribeMissingLinkType(name));
                continue;
            }

            if (type.From != itemType.Name)
            {
                problems.Add(PlaceOf(name), $"Starts at the item type '{type.From}', and not at '{itemType.Name}'.");
                continue;
            }

            var seen = new HashSet<int>();
            for (var i = 0; i < (targets?.Count ?? 0); i++)
            {
                var place = $"{PlaceOf(name)}[{i}]";
                if (ToId(targets![i]) is not { } id || !ends.TryGetValue(id, out var end))
                {
                    problems.Add(place, LinkService.NoSuchItem(targets[i]));
                }
                else if (end.Type != type.To)
                {
                    problems.Add(place, LinkService.WrongType(type.To, end, workflow));
                }
                else if (!seen.Add(end.ItemId))
                {
                    problems.Add(place, "Is there twice.");
                }
                else
                {
                    read.Add(new NewItemLink(Guid.NewGuid(), type.Name, end.ItemId, end.Version));
                }
            }
        }

        return read;
    }

    private static string PlaceOf(string linkType) => $"links.{linkType}";

    private static Guid? ToId(string? text) => Guid.TryParse(text, out var id) ? id : null;
}
