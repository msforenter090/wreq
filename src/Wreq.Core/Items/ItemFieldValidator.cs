using Wreq.Core.Common;
using Wreq.Core.Workflows;

namespace Wreq.Core.Items;

/// <summary>Checks an item's field values against its type in the project's workflow.</summary>
public static class ItemFieldValidator
{
    /// <returns>The values in the order the workflow declares the fields; empty optional fields are left out.</returns>
    public static IReadOnlyDictionary<string, FieldValue> Validate(
        ItemTypeDefinition type,
        IReadOnlyDictionary<string, object?> values,
        List<ValidationError> errors)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(errors);

        foreach (var name in values.Keys)
        {
            if (!type.Fields.Any(f => f.Name == name))
            {
                errors.Add(new($"fields.{name}", $"Item type '{type.Name}' has no field '{name}'."));
            }
        }

        var result = new Dictionary<string, FieldValue>(StringComparer.Ordinal);
        foreach (var field in type.Fields)
        {
            var path = $"fields.{field.Name}";
            values.TryGetValue(field.Name, out var raw);
            if (raw is null || (raw is string s && string.IsNullOrWhiteSpace(s)))
            {
                if (field.Required)
                {
                    errors.Add(new(path, "Required."));
                }

                continue;
            }

            var value = Convert(field, raw, path, errors);
            if (value is not null)
            {
                result.Add(field.Name, value);
            }
        }

        return result;
    }

    private static FieldValue? Convert(FieldDefinition field, object raw, string path, List<ValidationError> errors)
    {
        switch (field.Type)
        {
            case FieldType.Integer:
                if (raw is not long number)
                {
                    errors.Add(new(path, "Must be a whole number."));
                    return null;
                }

                if (field.Min is { } min && number < min)
                {
                    errors.Add(new(path, $"Must be at least {min}."));
                    return null;
                }

                if (field.Max is { } max && number > max)
                {
                    errors.Add(new(path, $"Must be at most {max}."));
                    return null;
                }

                return FieldValue.Integer(number);

            case FieldType.Enum:
                if (raw is not string choice || !field.Values.Contains(choice))
                {
                    errors.Add(new(path, $"Must be one of: {string.Join(", ", field.Values)}."));
                    return null;
                }

                return FieldValue.Text(choice);

            case FieldType.Markdown:
                if (raw is not string markdown)
                {
                    errors.Add(new(path, "Must be a string of Markdown."));
                    return null;
                }

                return FieldValue.Markdown(markdown);

            default:
                if (raw is not string text)
                {
                    errors.Add(new(path, "Must be a string."));
                    return null;
                }

                return FieldValue.Text(text);
        }
    }
}
