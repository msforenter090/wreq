using System.Globalization;
using System.Text;
using Wreq.Core.Files;
using Wreq.Core.Seeding;

namespace Wreq.Infrastructure.Seeding;

/// <summary>
/// Writes a seed file as a person would: one key on each line, short maps in one line, and quotes only where they are needed. YAML
/// has many rules for that. Instead of knowing them all, this reads each value again, and takes a form that gives the same.
/// </summary>
public sealed class SeedWriter(IYamlReader yaml) : ISeedWriter
{
    // How a value is read depends on what comes after it too. So it is tried in the middle of a map and at its end.
    private static readonly string[] _onItsLine = ["- key: {0}\n  other: value\n", "- other: value\n  key: {0}\n\n- other: value\n"];
    private static readonly string[] _inBraces = ["- {{ key: {0}, other: value }}\n", "- {{ other: value, key: {0} }}\n"];

    // An item is at the third character, its keys at the fifth. So the lines of a long text start at the seventh.
    private const string Margin = "      ";

    public string Write(SeedFile file)
    {
        var text = new StringBuilder("project:\n");
        text.Append($"  key: {Line(file.ProjectKey!)}\n");
        text.Append($"  name: {Line(file.ProjectName!)}\n");
        text.Append($"  workflow: {{ name: {Short(file.WorkflowName!)}");
        text.Append(file.WorkflowVersion is { } version ? string.Create(CultureInfo.InvariantCulture, $", version: {version} }}\n") : " }\n");

        if (file.Items.Count > 0)
        {
            text.Append("\nitems:\n").AppendJoin('\n', file.Items.Select(Write));
        }

        if (file.Links.Count > 0)
        {
            text.Append("\nlinks:\n").AppendJoin("", file.Links.Select(link =>
                $"  - {{ type: {Short(link.Type)}, from: {Short(link.From)}, to: {Short(link.To)} }}\n"));
        }

        return text.ToString();
    }

    private string Write(SeedFileItem item)
    {
        var lines = new List<string> { $"id: {item.Id}", $"type: {Line(item.Type)}" };
        if (item.Status is { } status)
        {
            lines.Add($"status: {Line(status)}");
        }

        if (item.Path is { } path)
        {
            lines.Add($"path: {Line(path)}");
        }

        lines.AddRange(item.Fields.Select(field => $"{field.Key}: {Write(field.Value)}"));
        return $"  - {string.Join("\n    ", lines)}\n";
    }

    private string Write(DataNode value) => value switch
    {
        DataText { Value: var text } => Line(text),
        DataMap { Entries: [{ Key: "file", Value: DataText { Value: var name } }] } => $"{{ file: {Short(name)} }}",
        _ => throw new InvalidOperationException("A field in a seed file is a single value, or the name of a file."),
    };

    private string Line(string value) => Choose(
        _onItsLine,
        value,
        value.Contains('\n')
            ? $"|-\n{string.Join('\n', value.Split('\n').Select(line => line.Length == 0 ? line : Margin + line))}"
            : value);

    private string Short(string value) => Choose(_inBraces, value, value);

    /// <returns>The value as it is easy to read, or in quotes when it would be read as something else.</returns>
    private string Choose(string[] places, string value, string readable)
    {
        if (places.All(place => IsReadAs(value, place, readable)))
        {
            return readable;
        }

        var quoted = Quote(value);
        return places.All(place => IsReadAs(value, place, quoted))
            ? quoted
            : throw new InvalidOperationException($"This value cannot be written, because it is read as another one: {quoted}");
    }

    private bool IsReadAs(string value, string place, string written)
    {
        try
        {
            return yaml.Read(string.Format(CultureInfo.InvariantCulture, place, written)) is DataList { Items: [DataMap { Entries.Count: 2 } map, ..] }
                && map.Find("key") is DataText { IsNothing: false } read
                && read.Value == value
                && map.Find("other") is DataText { Value: "value" };
        }
        catch (DataFormatException)
        {
            return false;
        }
    }

    private static string Quote(string value)
    {
        var text = new StringBuilder("\"");
        foreach (var c in value)
        {
            text.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",

                // Other ends of a line, marks for the order of bytes, and what is no character at all.
                _ when char.IsControl(c) || c is '\u2028' or '\u2029' or '\uFEFF' or '\uFFFE' or '\uFFFF' =>
                    string.Create(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}"),
                _ => c.ToString(),
            });
        }

        return text.Append('"').ToString();
    }
}
