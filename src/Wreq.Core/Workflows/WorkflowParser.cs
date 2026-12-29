using System.Text.RegularExpressions;
using Wreq.Core.Common;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Wreq.Core.Workflows;

/// <summary>Parses and validates a workflow YAML file.</summary>
public static partial class WorkflowParser
{
    /// <summary>Version 1: statuses for the whole workflow. Version 2: statuses per item type, kinds, integer fields.</summary>
    public static readonly IReadOnlyList<int> SupportedSchemaVersions = [1, 2];

    public const int LatestSchemaVersion = 2;

    /// <summary>Field names the system sets on every item; a workflow cannot declare them (schema version 2).</summary>
    public static readonly IReadOnlySet<string> ReservedFieldNames = new HashSet<string>(
        ["id", "type", "status", "version", "path", "links", "createdAtUtc", "createdBy", "updatedAtUtc", "updatedBy"],
        StringComparer.OrdinalIgnoreCase);

    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .Build();

    public static Result<WorkflowDefinition> Parse(string yaml)
    {
        ArgumentNullException.ThrowIfNull(yaml);

        WorkflowFile? file;
        try
        {
            file = Deserializer.Deserialize<WorkflowFile?>(yaml);
        }
        catch (YamlException ex)
        {
            return Invalid(new ValidationError($"(line {ex.Start.Line}, column {ex.Start.Column})", Describe(ex)));
        }

        if (file is null)
        {
            return Invalid(new ValidationError("", "The workflow file is empty."));
        }

        var errors = new List<ValidationError>();
        var definition = Validate(file, errors);
        return errors.Count == 0 && definition is not null
            ? Result<WorkflowDefinition>.Success(definition)
            : Invalid([.. errors]);
    }

    private static WorkflowDefinition? Validate(WorkflowFile file, List<ValidationError> errors)
    {
        if (file.SchemaVersion is null)
        {
            errors.Add(new("schemaVersion", "Required."));
        }
        else if (!SupportedSchemaVersions.Contains(file.SchemaVersion.Value))
        {
            errors.Add(new("schemaVersion", $"Unsupported schema version {file.SchemaVersion}; use {string.Join(" or ", SupportedSchemaVersions)}."));
        }

        // An unsupported or missing version is already an error; check the rest against the latest rules.
        var version = file.SchemaVersion is { } v && SupportedSchemaVersions.Contains(v) ? v : LatestSchemaVersion;

        if (string.IsNullOrWhiteSpace(file.Name))
        {
            errors.Add(new("name", "Required."));
        }
        else if (!WorkflowNamePattern().IsMatch(file.Name))
        {
            errors.Add(new("name", "Use lowercase letters, digits and hyphens, starting with a letter or digit."));
        }

        WorkflowStatuses? shared = null;
        if (version == 1)
        {
            var statuses = ValidateStatuses("statuses", file.Statuses, errors);
            shared = new WorkflowStatuses(statuses, ValidateInitialStatus("initialStatus", file.InitialStatus, statuses, errors));
        }
        else
        {
            if (file.Statuses is not null)
            {
                errors.Add(new("statuses", "In schema version 2 each item type declares its own statuses."));
            }

            if (file.InitialStatus is not null)
            {
                errors.Add(new("initialStatus", "In schema version 2 each item type declares its own initial status."));
            }
        }

        var itemTypes = ValidateItemTypes(file.ItemTypes, version, shared, errors);
        var linkTypes = ValidateLinkTypes(file.LinkTypes, itemTypes, version, errors);

        return errors.Count > 0 ? null : new WorkflowDefinition(version, file.Name!, itemTypes, linkTypes);
    }

    private static List<ItemTypeDefinition> ValidateItemTypes(
        Dictionary<string, ItemTypeFile?>? source,
        int version,
        WorkflowStatuses? shared,
        List<ValidationError> errors)
    {
        var result = new List<ItemTypeDefinition>();
        if (source is null || source.Count == 0)
        {
            errors.Add(new("itemTypes", "Declare at least one item type."));
            return result;
        }

        var prefixes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, type) in source)
        {
            var path = $"itemTypes.{name}";
            if (!IdentifierPattern().IsMatch(name))
            {
                errors.Add(new(path, "Item type names are camelCase identifiers, e.g. 'acceptanceCriterion'."));
            }

            if (type is null)
            {
                errors.Add(new(path, version == 1 ? "Item type needs a prefix and fields." : "Item type needs a prefix, fields and statuses."));
                continue;
            }

            if (string.IsNullOrWhiteSpace(type.Prefix))
            {
                errors.Add(new($"{path}.prefix", "Required."));
            }
            else if (!PrefixPattern().IsMatch(type.Prefix))
            {
                errors.Add(new($"{path}.prefix", "Use 1 to 10 uppercase letters, e.g. 'REQ'."));
            }
            else if (!prefixes.TryAdd(type.Prefix, name))
            {
                errors.Add(new($"{path}.prefix", $"Prefix '{type.Prefix}' is already used by '{prefixes[type.Prefix]}'."));
            }

            var kind = ValidateKind(path, type.Kind, version, errors);
            var fields = ValidateFields(path, type.Fields, version, errors);
            WorkflowStatuses statuses;
            if (version == 1)
            {
                RejectInVersion1(type.Statuses, $"{path}.statuses", errors);
                RejectInVersion1(type.InitialStatus, $"{path}.initialStatus", errors);
                statuses = shared!;
            }
            else
            {
                var declared = ValidateStatuses($"{path}.statuses", type.Statuses, errors);
                statuses = new WorkflowStatuses(declared, ValidateInitialStatus($"{path}.initialStatus", type.InitialStatus, declared, errors));
                CheckTitle(path, fields, type.Fields, errors);
                if (kind == ItemKind.Document && type.Fields is { Count: > 0 } && !fields.Exists(f => f.Type == FieldType.Markdown))
                {
                    errors.Add(new($"{path}.fields", "A document type needs at least one markdown field for its content."));
                }
            }

            result.Add(new ItemTypeDefinition(name, type.Prefix ?? "", kind, fields, statuses.Values, statuses.Initial));
        }

        return result;
    }

    private static ItemKind ValidateKind(string typePath, string? kind, int version, List<ValidationError> errors)
    {
        if (kind is null)
        {
            return ItemKind.Item;
        }

        if (version == 1)
        {
            RejectInVersion1(kind, $"{typePath}.kind", errors);
            return ItemKind.Item;
        }

        switch (kind)
        {
            case "item":
                return ItemKind.Item;
            case "document":
                return ItemKind.Document;
            default:
                errors.Add(new($"{typePath}.kind", $"Unknown kind '{kind}'; use item or document."));
                return ItemKind.Item;
        }
    }

    // Every item type needs a title, so lists, baselines and change reports can label each item.
    private static void CheckTitle(string typePath, List<FieldDefinition> fields, Dictionary<string, FieldFile?>? declared, List<ValidationError> errors)
    {
        if (declared is null || declared.Count == 0)
        {
            return; // Already reported as "Declare at least one field."
        }

        var title = fields.Find(f => f.Name == "title");
        if (title is null && declared.ContainsKey("title"))
        {
            return; // Declared but invalid: its own error was reported.
        }

        if (title is null || title.Type != FieldType.String || !title.Required)
        {
            errors.Add(new($"{typePath}.fields.title", "Every item type needs title: { type: string, required: true }."));
        }
    }

    private static List<FieldDefinition> ValidateFields(
        string typePath,
        Dictionary<string, FieldFile?>? source,
        int version,
        List<ValidationError> errors)
    {
        var result = new List<FieldDefinition>();
        if (source is null || source.Count == 0)
        {
            errors.Add(new($"{typePath}.fields", "Declare at least one field."));
            return result;
        }

        foreach (var (name, field) in source)
        {
            var path = $"{typePath}.fields.{name}";
            if (!IdentifierPattern().IsMatch(name))
            {
                errors.Add(new(path, "Field names are camelCase identifiers, e.g. 'rationale'."));
            }
            else if (version >= 2 && ReservedFieldNames.Contains(name))
            {
                errors.Add(new(path, $"'{name}' is set by the system and cannot be declared as a field."));
            }

            if (field is null)
            {
                errors.Add(new(path, "Field needs a type."));
                continue;
            }

            FieldType? fieldType = field.Type switch
            {
                "string" => FieldType.String,
                "markdown" => FieldType.Markdown,
                "enum" => FieldType.Enum,
                "integer" when version >= 2 => FieldType.Integer,
                _ => null,
            };
            if (fieldType is null)
            {
                var message = field.Type switch
                {
                    null => "Required.",
                    "integer" => "The integer type needs schema version 2.",
                    _ => version == 1
                        ? $"Unknown type '{field.Type}'; use string, markdown or enum."
                        : $"Unknown type '{field.Type}'; use string, markdown, enum or integer.",
                };
                errors.Add(new($"{path}.type", message));
                continue;
            }

            var values = ValidateValues(path, field, fieldType.Value, errors);
            ValidateBounds(path, field, fieldType.Value, version, errors);
            result.Add(new FieldDefinition(name, fieldType.Value, field.Required ?? false, values, field.Min, field.Max));
        }

        return result;
    }

    private static List<string> ValidateValues(string path, FieldFile field, FieldType type, List<ValidationError> errors)
    {
        var values = new List<string>();
        if (type != FieldType.Enum)
        {
            if (field.Values is not null)
            {
                errors.Add(new($"{path}.values", "Only enum fields have values."));
            }

            return values;
        }

        if (field.Values is null || field.Values.Count == 0)
        {
            errors.Add(new($"{path}.values", "An enum field needs at least one value."));
            return values;
        }

        foreach (var value in field.Values)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                errors.Add(new($"{path}.values", "Values cannot be empty."));
            }
            else if (values.Contains(value))
            {
                errors.Add(new($"{path}.values", $"Duplicate value '{value}'."));
            }
            else
            {
                values.Add(value);
            }
        }

        return values;
    }

    private static void ValidateBounds(string path, FieldFile field, FieldType type, int version, List<ValidationError> errors)
    {
        if (version == 1)
        {
            RejectInVersion1(field.Min, $"{path}.min", errors);
            RejectInVersion1(field.Max, $"{path}.max", errors);
            return;
        }

        if (type != FieldType.Integer)
        {
            if (field.Min is not null)
            {
                errors.Add(new($"{path}.min", "Only integer fields have min and max."));
            }

            if (field.Max is not null)
            {
                errors.Add(new($"{path}.max", "Only integer fields have min and max."));
            }

            return;
        }

        if (field.Min is { } min && field.Max is { } max && min > max)
        {
            errors.Add(new($"{path}.min", $"min ({min}) is greater than max ({max})."));
        }
    }

    private static void RejectInVersion1(object? value, string path, List<ValidationError> errors)
    {
        if (value is not null)
        {
            errors.Add(new(path, "Needs schema version 2."));
        }
    }

    private static List<LinkTypeDefinition> ValidateLinkTypes(
        Dictionary<string, LinkTypeFile?>? source,
        List<ItemTypeDefinition> itemTypes,
        int version,
        List<ValidationError> errors)
    {
        var result = new List<LinkTypeDefinition>();
        if (source is null)
        {
            return result; // A workflow without links is allowed.
        }

        foreach (var (name, link) in source)
        {
            var path = $"linkTypes.{name}";
            if (!IdentifierPattern().IsMatch(name))
            {
                errors.Add(new(path, "Link type names are camelCase identifiers, e.g. 'derivesFrom'."));
            }

            if (link is null)
            {
                errors.Add(new(path, "Link type needs 'from' and 'to'."));
                continue;
            }

            CheckEnd(link.From, "from");
            CheckEnd(link.To, "to");
            if (version == 1)
            {
                RejectInVersion1(link.Required, $"{path}.required", errors);
            }

            result.Add(new LinkTypeDefinition(name, link.From ?? "", link.To ?? "", link.SuspectOnChange ?? false, link.Required ?? false));

            void CheckEnd(string? end, string key)
            {
                if (string.IsNullOrWhiteSpace(end))
                {
                    errors.Add(new($"{path}.{key}", "Required."));
                }
                else if (!itemTypes.Exists(t => t.Name == end))
                {
                    errors.Add(new($"{path}.{key}", $"Unknown item type '{end}'."));
                }
            }
        }

        foreach (var link in result.Where(l => l.Required && LeadsBackToItself(l, result)))
        {
            errors.Add(new($"linkTypes.{link.Name}.required",
                $"Required links lead from '{link.From}' back to '{link.From}', so its first item could never be created."));
        }

        return result;
    }

    // Follows the required links from the target of this one, looking for the item type it starts at.
    private static bool LeadsBackToItself(LinkTypeDefinition link, List<LinkTypeDefinition> linkTypes)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var next = new Queue<string>([link.To]);
        while (next.TryDequeue(out var type))
        {
            if (type == link.From)
            {
                return true;
            }

            if (seen.Add(type))
            {
                foreach (var follow in linkTypes.Where(l => l.Required && l.From == type))
                {
                    next.Enqueue(follow.To);
                }
            }
        }

        return false;
    }

    private static List<string> ValidateStatuses(string path, List<string?>? source, List<ValidationError> errors)
    {
        var result = new List<string>();
        if (source is null || source.Count == 0)
        {
            errors.Add(new(path, "Declare at least one status."));
            return result;
        }

        foreach (var status in source)
        {
            if (string.IsNullOrWhiteSpace(status) || !StatusPattern().IsMatch(status))
            {
                errors.Add(new(path, $"'{status}' is not a valid status; use lowercase letters, digits and hyphens."));
            }
            else if (result.Contains(status))
            {
                errors.Add(new(path, $"Duplicate status '{status}'."));
            }
            else
            {
                result.Add(status);
            }
        }

        return result;
    }

    private static string ValidateInitialStatus(string path, string? initial, List<string> statuses, List<ValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(initial))
        {
            errors.Add(new(path, "Required."));
            return "";
        }

        if (statuses.Count > 0 && !statuses.Contains(initial))
        {
            errors.Add(new(path, $"'{initial}' is not one of the declared statuses."));
        }

        return initial;
    }

    private static Result<WorkflowDefinition> Invalid(params ValidationError[] errors) =>
        Error.Validation("workflow.invalid", "The workflow file is not valid.", errors);

    private static string Describe(YamlException ex) =>
        ex.InnerException is { } inner ? $"{ex.Message} {inner.Message}" : ex.Message;

    private sealed record WorkflowStatuses(IReadOnlyList<string> Values, string Initial);

    [GeneratedRegex("^[a-z][a-zA-Z0-9]*$")]
    private static partial Regex IdentifierPattern();

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex WorkflowNamePattern();

    [GeneratedRegex("^[A-Z]{1,10}$")]
    private static partial Regex PrefixPattern();

    [GeneratedRegex("^[a-z][a-z0-9-]*$")]
    private static partial Regex StatusPattern();
}
