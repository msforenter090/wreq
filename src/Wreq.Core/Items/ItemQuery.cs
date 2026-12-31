using System.Globalization;
using System.Text.RegularExpressions;
using Wreq.Core.Workflows;

namespace Wreq.Core.Items;

/// <summary>
/// Reads the conditions of a search, such as <c>type=REQ</c> or <c>*:field.priority=must</c>. A condition that can never hold, such
/// as a status that no type has, is refused: an empty result would look as if there were no such items.
/// </summary>
public static partial class ItemQuery
{
    private const int MaxWordsLength = 200;

    public static Result<ItemFilter> Read(IReadOnlyList<KeyValuePair<string, string>> conditions, WorkflowDefinition workflow)
    {
        var problems = new Problems();
        var types = workflow.ItemTypes.ToList();
        var fields = new List<(string Place, string Prefix, string Field, string Text)>();
        var seen = new HashSet<string>();
        (string? path, string? status) = (null, null);
        IReadOnlyList<SearchWord> words = [];

        foreach (var (name, value) in conditions)
        {
            if (!seen.Add(name))
            {
                problems.Add(name, "Can be given only once.");
                continue;
            }

            switch (name)
            {
                case "q":
                    words = ReadWords(value, workflow, problems);
                    break;
                case "type":
                    var wanted = workflow.FindItemType(value);
                    if (wanted is null)
                    {
                        problems.Add(name, workflow.DescribeMissingType(value));
                    }

                    types.RemoveAll(type => wanted is not null && type != wanted);
                    break;
                case "kind":
                    ItemKind? kind = value switch { "item" => ItemKind.Item, "document" => ItemKind.Document, _ => null };
                    if (kind is null)
                    {
                        problems.Add(name, "Has to be item or document.");
                    }

                    types.RemoveAll(type => kind is not null && type.Kind != kind);
                    break;
                case "path":
                    path = ItemPath.Read(value, name, problems);
                    break;
                case "status":
                    status = value;
                    break;
                default:
                    if (FieldName().Match(name) is { Success: true } match)
                    {
                        fields.Add((name, match.Groups["prefix"].Value, match.Groups["field"].Value, value));
                    }
                    else
                    {
                        problems.Add(name, "Unknown condition. Possible: q, type, kind, path, status, REQ:field.name, *:field.name.");
                    }

                    break;
            }
        }

        foreach (var (place, prefix, field, text) in fields)
        {
            if (prefix != fields[0].Prefix)
            {
                problems.Add(place, $"All conditions for fields need the same prefix, here '{fields[0].Prefix}'.");
                continue;
            }

            var possible = TypesWith(field, prefix, text, place, workflow, problems);
            types.RemoveAll(type => possible is not null && !possible.Contains(type));
        }

        // Without a type that is left, nothing can be found anyway.
        if (status is not null && types.Count > 0 && !types.Any(type => type.Statuses.Contains(status)))
        {
            problems.Add(
                "status",
                $"There is no status '{status}' here. Possible: {string.Join(", ", types.SelectMany(t => t.Statuses).Distinct())}.");
        }

        return problems.Any
            ? problems.ToError("items.invalidQuery", "The search is not valid.")
            : new ItemFilter(
                [.. types.Select(type => type.Name)],
                path,
                status,
                words,
                [.. fields.Select(f => new FieldCondition(f.Field, f.Text, ReadNumber(f.Text)))]);
    }

    private static List<SearchWord> ReadWords(string text, WorkflowDefinition workflow, Problems problems)
    {
        if (text.Length > MaxWordsLength)
        {
            problems.Add("q", $"At most {MaxWordsLength} characters.");
            return [];
        }

        return [.. text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => new SearchWord(word, ReadItemNumber(word, workflow)))];
    }

    /// <summary>Reads a number that people use, such as <c>REQ-42</c> or <c>req-42</c>. Null when it is none.</summary>
    internal static ItemNumber? ReadItemNumber(string word, WorkflowDefinition workflow) =>
        Number().Match(word) is { Success: true } match
        && workflow.ItemTypes.FirstOrDefault(
            type => type.Prefix.Equals(match.Groups["prefix"].Value, StringComparison.OrdinalIgnoreCase)) is { } type
        && int.TryParse(match.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? new ItemNumber(type.Name, number)
            : null;

    /// <returns>The types that have the field in a form that can be compared. Null when there was a problem.</returns>
    private static List<ItemType>? TypesWith(
        string field, string prefix, string text, string place, WorkflowDefinition workflow, Problems problems)
    {
        var named = workflow.ItemTypes.Where(type => prefix == "*" || type == workflow.FindItemType(prefix)).ToList();
        if (named.Count == 0)
        {
            problems.Add(place, workflow.DescribeMissingType(prefix));
            return null;
        }

        var found = named
            .SelectMany(type => type.Fields.Where(f => f.Name == field), (type, declared) => (Type: type, Field: declared))
            .ToList();
        if (found.Count == 0)
        {
            problems.Add(place, prefix == "*"
                ? $"No item type has a field '{field}'."
                : $"The item type '{named[0].Name}' has no field '{field}'.");
            return null;
        }

        found.RemoveAll(f => f.Field.Type == FieldType.Markdown);
        if (found.Count == 0)
        {
            problems.Add(place, "Markdown fields cannot be filtered. Use q to search for words in them.");
            return null;
        }

        if (!found.Any(f => CanHold(f.Field, text)))
        {
            var values = found.SelectMany(f => f.Field.Values).Distinct().ToList();
            problems.Add(place, values.Count == 0 ? "Has to be a whole number." : $"Has to be one of: {string.Join(", ", values)}.");
            return null;
        }

        return [.. found.Select(f => f.Type)];
    }

    private static bool CanHold(Field field, string text) => field.Type switch
    {
        FieldType.Enum => field.Values.Contains(text),
        FieldType.Integer => ReadNumber(text) is not null,
        _ => true,
    };

    private static long? ReadNumber(string text) =>
        long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null;

    [GeneratedRegex(@"\A(?<prefix>\*|[A-Za-z]+):field\.(?<field>.+)\z", RegexOptions.Singleline)]
    private static partial Regex FieldName();

    [GeneratedRegex(@"\A(?<prefix>[A-Za-z]{1,10})-(?<number>[1-9][0-9]*)\z")]
    private static partial Regex Number();
}
