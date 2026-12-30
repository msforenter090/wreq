using System.Globalization;
using System.Text;
using Wreq.Core.Common;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;

namespace Wreq.Api.Mcp;

/// <summary>
/// Writes the answers of the MCP tools as short Markdown. Markdown fields stand between tags, e.g. <c>&lt;text&gt;</c>, because they
/// can have headings of their own. Who created or changed an item is left out.
/// </summary>
internal static class McpText
{
    private const string Title = "title";

    public static string Projects(IReadOnlyList<ProjectSummary> projects) => projects.Count == 0
        ? "There are no projects yet."
        : Lines(projects.Select(p => $"- {p.Key}: {p.Name} (workflow {p.WorkflowName}, version {p.WorkflowVersion})"));

    public static string Project(ProjectSummary project, WorkflowDefinition workflow, IReadOnlyList<StoredItem> items)
    {
        var perType = items.CountBy(i => i.Type).ToDictionary();
        var types = workflow.ItemTypes.Select(t =>
            $"- {t.Name} ({t.Prefix}{(t.Kind == ItemKind.Document ? ", document" : "")}), {Count(perType.GetValueOrDefault(t.Name), "item")}\n" +
            $"  - fields: {string.Join("; ", t.Fields.Select(Field))}\n" +
            $"  - statuses: {string.Join(", ", t.Statuses)}; new items are {t.InitialStatus}");
        var linkTypes = workflow.LinkTypes.Select(l =>
            $"- {l.Name}: {l.From} -> {l.To}" +
            (l.Required ? $"; every {l.From} has at least one" : "") +
            (l.SuspectOnChange ? $"; suspect after the {l.To} changes" : ""));
        var paths = items.CountBy(i => i.Path.ToString()).OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"- {p.Key}: {p.Value}");

        return $"""
            # {project.Name} ({project.Key})

            Workflow {project.WorkflowName}, version {project.WorkflowVersion}. {Count(items.Count, "item")}.

            ## Item types

            {Lines(types)}

            ## Link types

            {LinesOrNone(linkTypes)}

            ## Paths, with their number of items

            {LinesOrNone(paths)}
            """;
    }

    /// <param name="text">The words searched for: items that have them all in their title come first.</param>
    public static string Found(IReadOnlyList<StoredItem> items, string? text)
    {
        if (items.Count == 0)
        {
            return "No items found. Try fewer or other words, or fewer conditions; describe_project shows the types and paths.";
        }

        var words = text?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
        var listed = items
            .OrderByDescending(i => words.All(w => TitleOf(i).Contains(w, StringComparison.OrdinalIgnoreCase)))
            .Take(WreqTools.MaxListed)
            .Select(i => $"- {TitleOf(i)} ({i.Type}, {i.Status}, {i.Path}) id: {i.Id}");
        return $"{Amount(items.Count, "item", "found", "Add a condition to narrow the search.")}\n\n{Lines(listed)}";
    }

    /// <param name="older">The older version that was asked for, if any.</param>
    /// <param name="linked">The items at the ends of the links.</param>
    public static string Item(
        StoredItem item,
        ItemVersionDetails? older,
        WorkflowDefinition workflow,
        IReadOnlyList<Link> links,
        IReadOnlyDictionary<Guid, StoredItem> linked)
    {
        var fields = older?.Fields ?? item.Fields;
        var version = older is not null ? $"{older.Version}, an older one; the current version is {item.Version}"
            : item.Version > 1 ? $"{item.Version}, the current one; older ones can be read too"
            : "1";
        var changed = (older?.CreatedAtUtc ?? item.UpdatedAtUtc).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        var text = new StringBuilder($"""
            # {TextOf(fields, Title)}

            - id: {item.Id}
            - type: {item.Type}
            - status: {older?.Status ?? item.Status}
            - version: {version}
            - path: {item.Path}
            - {(older is null ? "last changed" : "version started")}: {changed} UTC

            """);
        AppendFields(text, item.Type, fields, workflow);

        // An item that needs a link to this one says something about it: the acceptance criteria of a requirement, the tests of a criterion.
        var parts = links.Where(l => l.To.Id == item.Id && workflow.FindLinkType(l.Type)?.Required == true && linked.ContainsKey(l.From.Id)).ToList();
        foreach (var group in parts.GroupBy(l => (Link: l.Type, Item: l.From.Type)))
        {
            text.Append(CultureInfo.InvariantCulture, $"\n## {Count(group.Count(), "item")} of type {group.Key.Item} (link {group.Key.Link})\n");
            foreach (var link in group)
            {
                var part = linked[link.From.Id];
                text.Append(CultureInfo.InvariantCulture, $"\n### {TitleOf(part)}\n\n- id: {part.Id}\n- status: {part.Status}\n");
                if (link.Suspect)
                {
                    text.Append(CultureInfo.InvariantCulture, $"- suspect: {Reviewed(link)}\n");
                }

                AppendFields(text, part.Type, part.Fields, workflow);
            }
        }

        var others = links.Except(parts).ToList();
        if (others.Count > 0)
        {
            text.Append("\n## Other links\n\n").Append(Lines(others.Select(l =>
            {
                var outgoing = l.From.Id == item.Id;
                var other = Named(outgoing ? l.To : l.From, linked);
                return (outgoing ? $"- this {l.Type} {other}" : $"- {other} {l.Type} this") + (l.Suspect ? $"; suspect: {Reviewed(l)}" : "");
            }))).Append('\n');
        }

        return text.ToString().TrimEnd();
    }

    public static string SuspectLinks(int total, IReadOnlyList<Link> links, IReadOnlyDictionary<Guid, StoredItem> linked) => total == 0
        ? "No link is suspect: nothing has changed since the links were last reviewed."
        : $"{Amount(total, "suspect link", "", "")}\n\n" +
          Lines(links.Select(l => $"- {Named(l.From, linked)} {l.Type} {Named(l.To, linked)}: {Reviewed(l)}"));

    /// <summary>What went wrong, with every detail, so the agent can correct its call.</summary>
    public static string Failure(Error error)
    {
        var details = (error.Details ?? []).Select(d => $"- {d.Path}: {d.Message}").ToList();
        var hint = error.Code switch
        {
            "project.notFound" => " list_projects gives the keys.",
            "item.notFound" => " Find the item with search_items.",
            "items.invalidQuery" => " describe_project shows the types, statuses and paths.",
            _ => "",
        };
        return error.Message + hint + (details.Count == 0 ? "" : "\n" + Lines(details));
    }

    /// <summary>The fields in the order of the workflow: short ones as a list, Markdown between tags. The title is left out.</summary>
    private static void AppendFields(StringBuilder text, string type, IReadOnlyDictionary<string, FieldValue> fields, WorkflowDefinition workflow)
    {
        var declared = (workflow.FindItemType(type)?.Fields ?? []).Where(f => f.Name != Title && fields.ContainsKey(f.Name)).ToList();
        foreach (var field in declared.Where(f => f.Type != FieldType.Markdown))
        {
            text.Append(CultureInfo.InvariantCulture, $"- {field.Name}: {TextOf(fields, field.Name)}\n");
        }

        foreach (var field in declared.Where(f => f.Type == FieldType.Markdown))
        {
            text.Append(CultureInfo.InvariantCulture, $"\n<{field.Name}>\n{TextOf(fields, field.Name).Trim()}\n</{field.Name}>\n");
        }
    }

    private static string Field(FieldDefinition field) =>
        field.Name + " (" + (field.Type == FieldType.Enum ? string.Join(" | ", field.Values) : field.Type.ToString().ToLowerInvariant()) +
        (field.Required ? ", required)" : ")");

    private static string Named(LinkedItem end, IReadOnlyDictionary<Guid, StoredItem> linked) =>
        linked.TryGetValue(end.Id, out var item) ? $"\"{TitleOf(item)}\" ({item.Type}, {item.Status}, id: {item.Id})" : $"{end.Type} {end.Id}";

    private static string Reviewed(Link link) => $"last reviewed against version {link.ReviewedVersion}, now version {link.To.Version}";

    private static string TitleOf(StoredItem item) => TextOf(item.Fields, Title);

    private static string TextOf(IReadOnlyDictionary<string, FieldValue> fields, string name) =>
        fields.TryGetValue(name, out var value) ? Convert.ToString(value.Value, CultureInfo.InvariantCulture)! : "";

    private static string Amount(int total, string what, string found, string advice)
    {
        var count = $"{Count(total, what)} {found}".TrimEnd();
        return total <= WreqTools.MaxListed ? $"{count}." : $"{count}, the first {WreqTools.MaxListed} are listed. {advice}".TrimEnd();
    }

    private static string Count(int count, string what) => $"{count} {what}{(count == 1 ? "" : "s")}";

    private static string LinesOrNone(IEnumerable<string> lines) => Lines(lines) is { Length: > 0 } text ? text : "None.";

    private static string Lines(IEnumerable<string> lines) => string.Join('\n', lines);
}
