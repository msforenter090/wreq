using System.Text.RegularExpressions;
using Wreq.Core.Files;

namespace Wreq.Core.Workflows;

/// <summary>Reads a workflow file, and finds everything that is wrong with it at once.</summary>
public sealed partial class WorkflowReader(IYamlReader yaml)
{
    private const string SupportedSchema = "2";
    private const int MaxNameLength = 100;

    // Names of the system, in upper or lower case. A field with such a name could not be told apart from them.
    private static readonly HashSet<string> _reservedFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "id", "type", "status", "version", "path", "links", "createdAtUtc", "createdBy", "updatedAtUtc", "updatedBy",
    };

    public Result<WorkflowDefinition> Read(string text)
    {
        var problems = new Problems();
        WorkflowDefinition? definition = null;
        try
        {
            if (MapReader.For(yaml.Read(text), "", problems) is { } file)
            {
                definition = ReadFile(file, problems);
            }
        }
        catch (DataFormatException e)
        {
            problems.Add("yaml", e.Message);
        }

        return problems.Any ? NotValid(problems) : definition!;
    }

    public static Error NotValid(Problems problems) => problems.ToError("workflow.invalid", "The workflow file is not valid.");

    private static WorkflowDefinition ReadFile(MapReader file, Problems problems)
    {
        if (file.Text("schemaVersion", isRequired: true) is { } schema and not SupportedSchema)
        {
            problems.Add("schemaVersion", $"Version '{schema}' is not supported. Only version {SupportedSchema} is.");
        }

        var name = file.Text("name", isRequired: true);
        CheckName(name, WorkflowName(), "name", "lowercase letters, digits and hyphens, starting with a letter or digit", problems);

        var itemTypes = file.Entries("itemTypes", isRequired: true);
        if (itemTypes is [])
        {
            problems.Add("itemTypes", "At least one item type is needed.");
        }

        var types = (itemTypes ?? []).Select(entry => ReadItemType(entry.Key, entry.Path, entry.Value, problems)).ToList();
        CheckPrefixes(types, problems);

        var links = (file.Entries("linkTypes") ?? [])
            .Select(entry => ReadLinkType(entry.Key, entry.Path, entry.Value, itemTypes?.Select(type => type.Key), problems))
            .OfType<LinkType>()
            .ToList();
        CheckCircles(links, problems);

        file.RefuseUnknownKeys();
        return new WorkflowDefinition(name ?? "", types, links);
    }

    private static ItemType ReadItemType(string name, string path, DataNode node, Problems problems)
    {
        CheckName(name, CamelCase(), path, "camelCase: letters and digits, starting with a lowercase letter", problems);
        if (MapReader.For(node, path, problems) is not { } type)
        {
            return new ItemType(name, ItemKind.Item, "", [], [], "", []);
        }

        var kind = type.Text("kind");
        if (kind is not (null or "item" or "document"))
        {
            problems.Add(type.PathOf("kind"), "Has to be item or document.");
        }

        var prefix = type.Text("prefix", isRequired: true);
        CheckName(prefix, Prefix(), type.PathOf("prefix"), "1 to 10 uppercase letters", problems);

        var entries = type.Entries("fields", isRequired: true);
        var fields = (entries ?? []).Select(entry => ReadField(entry.Key, entry.Path, entry.Value, problems)).ToList();
        if (entries is not null)
        {
            CheckTitle(fields, type.PathOf("fields"), problems);
            if (kind == "document" && !fields.Any(field => field.Type == FieldType.Markdown))
            {
                problems.Add(type.PathOf("fields"), "A document needs at least one field of the type markdown.");
            }
        }

        var statuses = type.Texts("statuses", isRequired: true);
        if (statuses is not null)
        {
            CheckStatuses(statuses, type.PathOf("statuses"), problems);
        }

        var initial = type.Text("initialStatus", isRequired: true);
        if (initial is not null && statuses is not null && !statuses.Contains(initial))
        {
            problems.Add(type.PathOf("initialStatus"), $"'{initial}' is not one of the statuses of this item type.");
        }

        var obsolete = type.Texts("obsoleteStatuses") ?? [];
        CheckObsoleteStatuses(obsolete, statuses, initial, type.PathOf("obsoleteStatuses"), problems);

        type.RefuseUnknownKeys();
        return new ItemType(
            name,
            kind == "document" ? ItemKind.Document : ItemKind.Item,
            prefix ?? "",
            fields,
            statuses ?? [],
            initial ?? "",
            obsolete);
    }

    private static void CheckTitle(List<Field> fields, string path, Problems problems)
    {
        // A title that is there but not right has said so already, unless it is only of another type or optional.
        if (fields.Find(field => field.Name == ItemType.TitleField) is not { Type: FieldType.String, IsRequired: true })
        {
            problems.Add($"{path}.title", "Every item type needs this field, as { type: string, required: true }.");
        }
    }

    private static void CheckStatuses(IReadOnlyList<string> statuses, string path, Problems problems)
    {
        if (statuses.Count == 0)
        {
            problems.Add(path, "At least one status is needed.");
        }

        var seen = new HashSet<string>();
        for (var i = 0; i < statuses.Count; i++)
        {
            CheckName(statuses[i], Status(), $"{path}[{i}]", "lowercase letters, digits and hyphens, starting with a letter", problems);
            if (!seen.Add(statuses[i]))
            {
                problems.Add($"{path}[{i}]", $"'{statuses[i]}' is there twice.");
            }
        }
    }

    private static void CheckObsoleteStatuses(
        IReadOnlyList<string> obsolete, IReadOnlyList<string>? statuses, string? initial, string path, Problems problems)
    {
        var seen = new HashSet<string>();
        for (var i = 0; i < obsolete.Count; i++)
        {
            if (!seen.Add(obsolete[i]))
            {
                problems.Add($"{path}[{i}]", $"'{obsolete[i]}' is there twice.");
            }
            else if (obsolete[i] == initial)
            {
                problems.Add($"{path}[{i}]", $"'{initial}' is the initial status, and a new item cannot be obsolete.");
            }
            else if (statuses?.Contains(obsolete[i]) == false)
            {
                problems.Add($"{path}[{i}]", $"'{obsolete[i]}' is not one of the statuses of this item type.");
            }
        }
    }

    private static Field ReadField(string name, string path, DataNode node, Problems problems)
    {
        CheckName(name, CamelCase(), path, "camelCase: letters and digits, starting with a lowercase letter", problems);
        if (_reservedFields.Contains(name))
        {
            problems.Add(path, "This name belongs to the system and cannot be a field.");
        }

        if (MapReader.For(node, path, problems) is not { } field)
        {
            return new Field(name, FieldType.String, false, [], null, null);
        }

        FieldType? type = field.Text("type", isRequired: true) switch
        {
            "string" => FieldType.String,
            "markdown" => FieldType.Markdown,
            "enum" => FieldType.Enum,
            "integer" => FieldType.Integer,
            _ => null,
        };
        if (type is null && field.Has("type"))
        {
            problems.Add(field.PathOf("type"), "Has to be string, markdown, enum or integer.");
        }

        var isRequired = field.Flag("required");
        var values = field.Texts("values", isRequired: type == FieldType.Enum);
        if (values is not null)
        {
            CheckValues(values, type, field.PathOf("values"), problems);
        }

        var (min, max) = (field.Number("min"), field.Number("max"));
        foreach (var limit in new[] { "min", "max" }.Where(limit => type is not (null or FieldType.Integer) && field.Has(limit)))
        {
            problems.Add(field.PathOf(limit), "Only a field of the type integer can have this.");
        }

        if (min > max)
        {
            problems.Add(field.PathOf("min"), "Must not be larger than max.");
        }

        field.RefuseUnknownKeys();
        return new Field(name, type ?? FieldType.String, isRequired, values ?? [], min, max);
    }

    private static void CheckValues(IReadOnlyList<string> values, FieldType? type, string path, Problems problems)
    {
        if (type is not (null or FieldType.Enum))
        {
            problems.Add(path, "Only a field of the type enum can have this.");
            return;
        }

        if (values.Count == 0)
        {
            problems.Add(path, "At least one value is needed.");
        }

        var seen = new HashSet<string>();
        for (var i = 0; i < values.Count; i++)
        {
            problems.CheckLine($"{path}[{i}]", values[i], MaxNameLength);
            if (!seen.Add(values[i]))
            {
                problems.Add($"{path}[{i}]", $"'{values[i]}' is there twice.");
            }
        }
    }

    /// <returns>Null when it does not connect two item types that exist.</returns>
    private static LinkType? ReadLinkType(
        string name, string path, DataNode node, IEnumerable<string>? itemTypes, Problems problems)
    {
        CheckName(name, CamelCase(), path, "camelCase: letters and digits, starting with a lowercase letter", problems);
        if (MapReader.For(node, path, problems) is not { } link)
        {
            return null;
        }

        var ends = new[] { "from", "to" }.Select(end => (End: end, Type: link.Text(end, isRequired: true))).ToList();
        var isKnown = true;
        foreach (var (end, type) in ends)
        {
            if (type is null || itemTypes?.Contains(type) != true)
            {
                isKnown = false;
                if (type is not null && itemTypes is not null)
                {
                    problems.Add(link.PathOf(end), $"There is no item type '{type}'.");
                }
            }
        }

        var result = new LinkType(
            name, ends[0].Type ?? "", ends[1].Type ?? "", link.Flag("suspectOnChange"), link.Flag("required"));
        link.RefuseUnknownKeys();
        return isKnown ? result : null;
    }

    private static void CheckPrefixes(List<ItemType> types, Problems problems)
    {
        var owners = new Dictionary<string, string>();
        foreach (var type in types.Where(type => type.Prefix.Length > 0 && !owners.TryAdd(type.Prefix, type.Name)))
        {
            problems.Add($"itemTypes.{type.Name}.prefix", $"The item type '{owners[type.Prefix]}' already has this prefix.");
        }
    }

    /// <summary>If required links lead from an item type back to itself, the first item could never be created.</summary>
    private static void CheckCircles(List<LinkType> links, Problems problems)
    {
        var required = links.Where(link => link.IsRequired).ToLookup(link => link.From, link => link.To);
        foreach (var link in links.Where(link => link.IsRequired && Leads(link.To, link.From)))
        {
            problems.Add($"linkTypes.{link.Name}", "The required links form a circle, so the first item could never be created.");
        }

        // Without recursion, because a file with a very long chain of links would use up the stack and end the program.
        bool Leads(string from, string to)
        {
            var seen = new HashSet<string> { from };
            var next = new Stack<string>(seen);
            while (next.TryPop(out var type))
            {
                if (type == to)
                {
                    return true;
                }

                foreach (var target in required[type].Where(seen.Add))
                {
                    next.Push(target);
                }
            }

            return false;
        }
    }

    private static void CheckName(string? name, Regex allowed, string path, string description, Problems problems)
    {
        if (name is null)
        {
            return;
        }

        if (!allowed.IsMatch(name))
        {
            problems.Add(path, $"The name can only have {description}.");
        }
        else if (name.Length > MaxNameLength)
        {
            problems.Add(path, $"The name can have at most {MaxNameLength} characters.");
        }
    }

    // \z and not $, which would also allow a line break at the end
    [GeneratedRegex(@"\A[a-z0-9][a-z0-9-]*\z")]
    private static partial Regex WorkflowName();

    [GeneratedRegex(@"\A[a-z][a-zA-Z0-9]*\z")]
    private static partial Regex CamelCase();

    [GeneratedRegex(@"\A[A-Z]{1,10}\z")]
    private static partial Regex Prefix();

    [GeneratedRegex(@"\A[a-z][a-z0-9-]*\z")]
    private static partial Regex Status();
}
