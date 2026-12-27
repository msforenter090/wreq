using System.Text.RegularExpressions;
using Wreq.Core.Common;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Wreq.Core.Workflows;

/// <summary>Parses and validates a workflow YAML file.</summary>
public static partial class WorkflowParser
{
    public const int SupportedSchemaVersion = 1;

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
        else if (file.SchemaVersion != SupportedSchemaVersion)
        {
            errors.Add(new("schemaVersion", $"Unsupported schema version {file.SchemaVersion}; expected {SupportedSchemaVersion}."));
        }

        if (string.IsNullOrWhiteSpace(file.Name))
        {
            errors.Add(new("name", "Required."));
        }
        else if (!WorkflowNamePattern().IsMatch(file.Name))
        {
            errors.Add(new("name", "Use lowercase letters, digits and hyphens, starting with a letter or digit."));
        }

        var itemTypes = ValidateItemTypes(file.ItemTypes, errors);
        var linkTypes = ValidateLinkTypes(file.LinkTypes, itemTypes, errors);
        var statuses = ValidateStatuses(file.Statuses, errors);

        if (string.IsNullOrWhiteSpace(file.InitialStatus))
        {
            errors.Add(new("initialStatus", "Required."));
        }
        else if (statuses.Count > 0 && !statuses.Contains(file.InitialStatus))
        {
            errors.Add(new("initialStatus", $"'{file.InitialStatus}' is not one of the declared statuses."));
        }

        return errors.Count > 0
            ? null
            : new WorkflowDefinition(file.SchemaVersion!.Value, file.Name!, itemTypes, linkTypes, statuses, file.InitialStatus!);
    }

    private static List<ItemTypeDefinition> ValidateItemTypes(Dictionary<string, ItemTypeFile?>? source, List<ValidationError> errors)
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
                errors.Add(new(path, "Item type needs a prefix and fields."));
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

            result.Add(new ItemTypeDefinition(name, type.Prefix ?? "", ValidateFields(path, type.Fields, errors)));
        }

        return result;
    }

    private static List<FieldDefinition> ValidateFields(string typePath, Dictionary<string, FieldFile?>? source, List<ValidationError> errors)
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
                _ => null,
            };
            if (fieldType is null)
            {
                errors.Add(new($"{path}.type", field.Type is null ? "Required." : $"Unknown type '{field.Type}'; use string, markdown or enum."));
                continue;
            }

            var values = new List<string>();
            if (fieldType == FieldType.Enum)
            {
                if (field.Values is null || field.Values.Count == 0)
                {
                    errors.Add(new($"{path}.values", "An enum field needs at least one value."));
                }
                else
                {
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
                }
            }
            else if (field.Values is not null)
            {
                errors.Add(new($"{path}.values", "Only enum fields have values."));
            }

            result.Add(new FieldDefinition(name, fieldType.Value, field.Required ?? false, values));
        }

        return result;
    }

    private static List<LinkTypeDefinition> ValidateLinkTypes(
        Dictionary<string, LinkTypeFile?>? source,
        List<ItemTypeDefinition> itemTypes,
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
            result.Add(new LinkTypeDefinition(name, link.From ?? "", link.To ?? "", link.SuspectOnChange ?? false));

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

        return result;
    }

    private static List<string> ValidateStatuses(List<string?>? source, List<ValidationError> errors)
    {
        var result = new List<string>();
        if (source is null || source.Count == 0)
        {
            errors.Add(new("statuses", "Declare at least one status."));
            return result;
        }

        foreach (var status in source)
        {
            if (string.IsNullOrWhiteSpace(status) || !StatusPattern().IsMatch(status))
            {
                errors.Add(new("statuses", $"'{status}' is not a valid status; use lowercase letters, digits and hyphens."));
            }
            else if (result.Contains(status))
            {
                errors.Add(new("statuses", $"Duplicate status '{status}'."));
            }
            else
            {
                result.Add(status);
            }
        }

        return result;
    }

    private static Result<WorkflowDefinition> Invalid(params ValidationError[] errors) =>
        Error.Validation("workflow.invalid", "The workflow file is not valid.", errors);

    private static string Describe(YamlException ex) =>
        ex.InnerException is { } inner ? $"{ex.Message} {inner.Message}" : ex.Message;

    [GeneratedRegex("^[a-z][a-zA-Z0-9]*$")]
    private static partial Regex IdentifierPattern();

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex WorkflowNamePattern();

    [GeneratedRegex("^[A-Z]{1,10}$")]
    private static partial Regex PrefixPattern();

    [GeneratedRegex("^[a-z][a-z0-9-]*$")]
    private static partial Regex StatusPattern();
}
