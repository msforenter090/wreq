using System.Text.RegularExpressions;
using Wreq.Core.Common;
using Wreq.Core.Workflows;

namespace Wreq.Core.Items;

/// <summary>
/// Reads an item search from query parameters: <c>q</c> (words), <c>type</c>, <c>kind</c>, <c>path</c>, <c>status</c>, and field conditions
/// <c>&lt;prefix&gt;:field.&lt;name&gt;=&lt;value&gt;</c>, where the prefix is an item type's prefix or <c>*</c> for every type.
/// Checks only the syntax; whether types and fields exist is checked against the workflow by the service.
/// </summary>
public static partial class ItemSearchParser
{
    public static Result<ItemSearch> Parse(IEnumerable<KeyValuePair<string, IReadOnlyList<string?>>> query)
    {
        ArgumentNullException.ThrowIfNull(query);

        var errors = new List<ValidationError>();
        string? type = null;
        ItemKind? kind = null;
        ItemPath? path = null;
        string? text = null;
        string? status = null;
        var fields = new List<FieldFilter>();

        foreach (var (key, values) in query)
        {
            if (values.Count != 1 || string.IsNullOrEmpty(values[0]))
            {
                errors.Add(new(key, "Give exactly one value."));
                continue;
            }

            var value = values[0]!;
            switch (key)
            {
                case "q":
                    text = value;
                    break;
                case "type":
                    type = value;
                    break;
                case "status":
                    status = value;
                    break;
                case "kind":
                    kind = value switch
                    {
                        "item" => ItemKind.Item,
                        "document" => ItemKind.Document,
                        _ => null,
                    };
                    if (kind is null)
                    {
                        errors.Add(new(key, "Use item or document."));
                    }

                    break;
                case "path":
                    var parsed = ItemPath.Parse(value, key);
                    if (parsed.IsSuccess)
                    {
                        path = parsed.Value;
                    }
                    else
                    {
                        errors.AddRange(parsed.Error!.Details!);
                    }

                    break;
                default:
                    var match = FieldKeyPattern().Match(key);
                    if (!match.Success)
                    {
                        errors.Add(new(key, "Unknown query parameter; use q, type, kind, path, status or <prefix>:field.<name>, e.g. REQ:field.kind."));
                    }
                    else if (fields.Count > 0 && fields[0].Prefix != match.Groups["prefix"].Value)
                    {
                        errors.Add(new(key, $"All field conditions must use the same prefix; the first one uses '{fields[0].Prefix}'."));
                    }
                    else
                    {
                        fields.Add(new FieldFilter(match.Groups["prefix"].Value, match.Groups["field"].Value, value));
                    }

                    break;
            }
        }

        return errors.Count > 0
            ? Error.Validation("items.invalidQuery", "The search is not valid.", errors)
            : new ItemSearch(type, kind, path, fields, text, status);
    }

    [GeneratedRegex(@"^(?<prefix>\*|[A-Z]{1,10}):field\.(?<field>[a-z][a-zA-Z0-9]*)$")]
    private static partial Regex FieldKeyPattern();
}
