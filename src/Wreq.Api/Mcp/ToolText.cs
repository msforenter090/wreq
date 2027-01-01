using System.Globalization;
using System.Text;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;

namespace Wreq.Api.Mcp;

/// <summary>Writes what the services give as a short text. An agent pays for every word of it.</summary>
internal static class ToolText
{
    public static string OfProjects(IReadOnlyList<Project> projects) => projects.Count == 0
        ? "There are no projects yet."
        : Lines(projects.Select(p => $"- {p.Key}: {p.Name} (workflow {p.Workflow.Name}, version {p.Workflow.Version})"));

    public static string OfWorkflow(string project, DefinedWorkflow workflow, IReadOnlyList<PathCount> paths)
    {
        var definition = workflow.Definition;
        var text = new StringBuilder($"{project} uses version {workflow.Workflow.Version} of the workflow {definition.Name}.\n");
        text.Append("\nStatuses, the same for all items, with what can follow:\n");
        text.AppendJoin("", ItemStatus.All.Select(status => $"- {Describe(status, definition.Flow.NextOf(status))}\n"));
        text.Append("\nItem types, with their prefix and fields:\n");
        foreach (var type in definition.ItemTypes)
        {
            text.Append($"- {type.Name} ({type.Prefix}{(type.Kind == ItemKind.Document ? ", a document" : "")})\n");
            text.AppendJoin("", type.Fields.Select(field => $"  - {Describe(field)}\n"));
        }

        text.Append(definition.LinkTypes.Count == 0 ? "\nThere are no link types.\n" : "\nLink types:\n");
        text.AppendJoin("", definition.LinkTypes.Select(type => $"- {Describe(type)}\n"));
        text.Append(paths.Count == 0
            ? "\nThe project has no items yet."
            : "\nPaths, with the number of items at each. A search for a path also finds what is below it:\n");
        text.Append(Lines(paths.Select(path => $"- {path.Path}: {path.Count}")));
        return text.ToString();
    }

    /// <param name="max">How many items are listed. The others are only counted.</param>
    public static string OfFound(IReadOnlyList<TypedItem> found, int max)
    {
        var first = found.Count switch
        {
            0 => "No item fits. Try fewer or other words. describe_project says which types, statuses and paths there are.",
            1 => "1 item fits:\n",
            _ when found.Count <= max => $"{found.Count} items fit:\n",
            _ => $"{found.Count} items fit ({string.Join(", ", found.CountBy(i => i.Type.Name).Select(t => $"{t.Value} {t.Key}"))}). "
                + $"These are the first {max}. Narrow the search with more words, a type, a path or a status to see the others:\n",
        };
        return first + Lines(found.Take(max).Select(item =>
            $"- {item.Number} {item.Item.Title} ({item.Type.Name}, {item.Item.Version.Status}, {item.Item.Path}) id: {item.Item.PublicId}"));
    }

    public static string OfItem(ItemInFull read)
    {
        var text = new StringBuilder();
        var (item, older) = (read.Item, read.Older);
        if (older is null)
        {
            Append(text, item, item.Item.Version, item.Item.Fields, []);
        }
        else
        {
            var current = item.Item.Version;
            text.Append($"This is version {older.Version.Version}. The current one is version {current.Version}, {current.Status}.\n\n");
            Append(text, item, older.Version, older.Fields, []);
        }

        // A part says itself how it is linked to the item.
        var parts = read.Parts.Select(part => part.Item.Id).ToHashSet();
        var others = read.Links.Where(link => !parts.Contains(link.Link.From.ItemId)).ToList();
        if (others.Count > 0)
        {
            text.Append(older is null ? "\nLinks:\n" : "\nLinks, as they are now:\n");
            text.AppendJoin("", others.Select(link => $"- {DescribeFrom(item, link)}\n"));
        }

        foreach (var part in read.Parts)
        {
            text.Append("\n---\n");
            Append(text, part, part.Item.Version, part.Item.Fields, read.Links.Where(link => link.Link.From.ItemId == part.Item.Id));
        }

        return text.ToString().TrimEnd('\n');
    }

    public static string OfSuspectLinks(IReadOnlyList<TypedLink> links) => links.Count == 0
        ? "No link is in doubt."
        : (links.Count == 1 ? "1 link is in doubt:\n" : $"{links.Count} links are in doubt:\n")
            + Lines(links.Select(link =>
                $"- {Describe(link.Link.From, link.FromType)}\n  {link.Type.Name}: {Describe(link.Link.To, link.ToType)}\n"
                + $"  {DescribeDoubt(link)}"))
            + "\nTo see what has changed, read the item after the colon with get_item, once with the older version and once without.";

    /// <param name="toOwner">For a part: its links to the item that was asked for.</param>
    private static void Append(
        StringBuilder text,
        TypedItem item,
        ItemVersion version,
        IReadOnlyDictionary<string, FieldValue> fields,
        IEnumerable<TypedLink> toOwner)
    {
        text.Append($"{item.Number} {Item.TitleIn(fields)}\n");
        text.Append($"({item.Type.Name}, {version.Status}, {item.Item.Path}) id: {item.Item.PublicId}\n");
        text.Append($"version {version.Version}, started on {Day(version.CreatedAtUtc)} by {version.CreatedBy.Name}\n");
        text.AppendJoin("", toOwner.Select(link => $"{link.Type.Name} {link.ToNumber}{DoubtIn(link)}\n"));
        text.Append('\n');
        foreach (var field in item.Type.Fields.Where(field => field.Name != ItemType.TitleField))
        {
            switch (fields.GetValueOrDefault(field.Name))
            {
                case TextValue value:
                    text.Append($"{field.Name}: {value.Text}\n");
                    break;
                case IntegerValue value:
                    text.Append(CultureInfo.InvariantCulture, $"{field.Name}: {value.Number}\n");
                    break;
                case MarkdownValue value:
                    // Moved in, so that nothing in the text looks like the next field.
                    text.Append($"{field.Name}:\n");
                    text.AppendJoin("", value.Text.TrimEnd().Split('\n').Select(line => line.Length == 0 ? "\n" : $"  {line}\n"));
                    break;
            }
        }
    }

    private static string Describe(string status, IReadOnlyList<string> next) => status switch
    {
        ItemStatus.Draft => $"{status}, where every item starts: {string.Join(", ", next)}",
        ItemStatus.Obsolete => $"{status}: nothing, this is the end",
        _ => $"{status}: {string.Join(", ", next)}",
    };

    private static string Describe(Field field)
    {
        var limits = (field.Min, field.Max) switch
        {
            ({ } min, { } max) => $" from {min} to {max}",
            ({ } min, null) => $" from {min}",
            (null, { } max) => $" up to {max}",
            _ => "",
        };
        var type = field.Type == FieldType.Enum ? $"one of {string.Join(", ", field.Values)}" : field.Type.ToString().ToLowerInvariant();
        return $"{field.Name}{(field.IsRequired ? " (required)" : "")}: {type}{limits}";
    }

    private static string Describe(LinkType type) =>
        $"{type.Name}: from {type.From} to {type.To}"
        + (type.IsRequired ? $". Every {type.From} has one" : "")
        + (type.SuspectOnChange ? $". In doubt when the {type.To} gets a new version" : "");

    /// <summary>A link as it looks from one of its two items.</summary>
    private static string DescribeFrom(TypedItem item, TypedLink link) => link.Link.From.ItemId == item.Item.Id
        ? $"{link.Type.Name}: {Describe(link.Link.To, link.ToType)}{DoubtIn(link)}"
        : $"{link.Type.Name} this: {Describe(link.Link.From, link.FromType)}{DoubtIn(link)}";

    private static string Describe(LinkEnd end, ItemType type) =>
        $"{type.NumberOf(end.Number)} {end.Title} ({end.Type}, {end.Status}) id: {end.PublicId}";

    private static string DoubtIn(TypedLink link) => link.IsSuspect ? $". In doubt: {DescribeDoubt(link)}" : "";

    private static string DescribeDoubt(TypedLink link) =>
        $"last reviewed with version {link.Link.ReviewedVersion} of {link.ToNumber}, which is now at version {link.Link.To.Version}";

    private static string Day(DateTime time) => time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Lines(IEnumerable<string> lines) => string.Join('\n', lines);
}
