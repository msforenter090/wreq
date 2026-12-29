using Wreq.Core.Common;
using Wreq.Core.Workflows;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Wreq.Core.Seeding;

/// <summary>
/// Parses a seed file and checks its shape: required keys, unique seed ids, links that name items of the file.
/// Whether items and links fit the workflow is left to the item and link services, while seeding.
/// A field can take its text from a file next to the seed file: <c>text: { file: docs/architecture.md }</c>.
/// </summary>
public static class SeedParser
{
    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .Build();

    /// <param name="yaml">The seed file.</param>
    /// <param name="readFile">
    /// Reads a file named in the seed file, or returns null when it does not exist. The name is relative to the folder of the seed
    /// file, uses <c>/</c>, and never leads out of that folder. Without a reader no file exists.
    /// </param>
    public static Result<SeedDefinition> Parse(string yaml, Func<string, string?>? readFile = null)
    {
        ArgumentNullException.ThrowIfNull(yaml);

        SeedFile? file;
        try
        {
            file = Deserializer.Deserialize<SeedFile?>(yaml);
        }
        catch (YamlException ex)
        {
            var message = ex.InnerException is { } inner ? $"{ex.Message} {inner.Message}" : ex.Message;
            return Invalid(new ValidationError($"(line {ex.Start.Line}, column {ex.Start.Column})", message));
        }

        if (file is null)
        {
            return Invalid(new ValidationError("", "The seed file is empty."));
        }

        var errors = new List<ValidationError>();
        var project = ParseProject(file.Project, errors);
        var workflow = ParseWorkflow(file.Project?.Workflow, errors);
        var items = ParseItems(file.Items, readFile ?? (_ => null), errors);
        var links = ParseLinks(file.Links, items, errors);

        return errors.Count == 0
            ? new SeedDefinition(project!, workflow!, items, links)
            : Invalid([.. errors]);
    }

    private static SeedProject? ParseProject(SeedProjectFile? project, List<ValidationError> errors)
    {
        if (project is null)
        {
            errors.Add(new("project", "Required."));
            return null;
        }

        Require("project.key", project.Key, errors);
        Require("project.name", project.Name, errors);
        return new SeedProject(project.Key ?? "", project.Name ?? "");
    }

    private static SeedWorkflow? ParseWorkflow(SeedWorkflowFile? workflow, List<ValidationError> errors)
    {
        if (workflow is null)
        {
            errors.Add(new("project.workflow", "Required."));
            return null;
        }

        Require("project.workflow.name", workflow.Name, errors);
        if (workflow.Version is < 1)
        {
            errors.Add(new("project.workflow.version", "Must be at least 1."));
        }

        return new SeedWorkflow(workflow.Name ?? "", workflow.Version);
    }

    private static List<SeedItem> ParseItems(
        List<Dictionary<string, object?>?>? items, Func<string, string?> readFile, List<ValidationError> errors)
    {
        var result = new List<SeedItem>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < (items?.Count ?? 0); i++)
        {
            var item = items![i];
            var path = $"items[{i}]";
            if (item is null)
            {
                errors.Add(new(path, "Empty item."));
                continue;
            }

            var id = Text(item, "id", path, errors);
            var type = Text(item, "type", path, errors);
            var itemPath = item.TryGetValue("path", out var p) ? p as string : null;
            if (p is not null and not string)
            {
                errors.Add(new($"{path}.path", "Must be a string."));
            }

            if (id is not null && !ids.Add(id))
            {
                errors.Add(new($"{path}.id", $"Another item already has id '{id}'."));
            }

            var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var (key, value) in item)
            {
                if (key is "id" or "type" or "path")
                {
                    continue;
                }

                if (WorkflowParser.ReservedFieldNames.Contains(key))
                {
                    errors.Add(new($"{path}.{key}", "Set by the system; remove it. Items start in their type's initial status."));
                    continue;
                }

                fields.Add(key, value is IDictionary<object, object> map ? TextFromFile(map, $"{path}.{key}", readFile, errors) : value);
            }

            if (id is not null && type is not null)
            {
                result.Add(new SeedItem(id, type, itemPath, fields));
            }
        }

        return result;
    }

    private static string? TextFromFile(
        IDictionary<object, object> map, string path, Func<string, string?> readFile, List<ValidationError> errors)
    {
        if (map.Count != 1 || !map.TryGetValue("file", out var value) || value is not string name)
        {
            errors.Add(new(path, "Must be a text, or { file: <name> } to take the text from a file."));
            return null;
        }

        if (name.Contains('\\') || name.Contains(':') || name.Split('/').Any(part => part is "" or "." or ".."))
        {
            errors.Add(new($"{path}.file", "Must be the name of a file in the folder of the seed file or below it, e.g. docs/architecture.md."));
            return null;
        }

        if (readFile(name) is not { } text)
        {
            errors.Add(new($"{path}.file", $"'{name}' does not exist in the folder of the seed file."));
            return null;
        }

        // Editors end a file with a line break that is not part of its text, and some of them with \r\n.
        return text.ReplaceLineEndings("\n").TrimEnd();
    }

    private static List<SeedLink> ParseLinks(List<SeedLinkFile?>? links, List<SeedItem> items, List<ValidationError> errors)
    {
        var ids = items.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        var result = new List<SeedLink>();
        for (var i = 0; i < (links?.Count ?? 0); i++)
        {
            var link = links![i];
            var path = $"links[{i}]";
            if (link is null)
            {
                errors.Add(new(path, "Empty link."));
                continue;
            }

            Require($"{path}.type", link.Type, errors);
            RequireItem($"{path}.from", link.From, ids, errors);
            RequireItem($"{path}.to", link.To, ids, errors);
            result.Add(new SeedLink(link.Type ?? "", link.From ?? "", link.To ?? ""));
        }

        return result;
    }

    private static string? Text(Dictionary<string, object?> item, string key, string path, List<ValidationError> errors)
    {
        if (!item.TryGetValue(key, out var value) || value is null || (value is string s && string.IsNullOrWhiteSpace(s)))
        {
            errors.Add(new($"{path}.{key}", "Required."));
            return null;
        }

        if (value is not string text)
        {
            errors.Add(new($"{path}.{key}", "Must be a string."));
            return null;
        }

        return text;
    }

    private static void Require(string path, string? value, List<ValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add(new(path, "Required."));
        }
    }

    private static void RequireItem(string path, string? id, HashSet<string> ids, List<ValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            errors.Add(new(path, "Required."));
        }
        else if (!ids.Contains(id))
        {
            errors.Add(new(path, $"No item in the seed file has id '{id}'."));
        }
    }

    private static Result<SeedDefinition> Invalid(params ValidationError[] errors) =>
        Error.Validation("seed.invalid", "The seed file is not valid.", errors);
}
