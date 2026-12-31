using System.Text.RegularExpressions;
using Wreq.Core.Workflows;

namespace Wreq.Core.Items;

/// <summary>Checks the values of the fields of an item against its type.</summary>
public static partial class FieldCheck
{
    /// <param name="given">A value is a text, a <see cref="long"/> or null. Anything else fits no field.</param>
    /// <param name="reported">Fields that already have a problem, so nothing more is said about them.</param>
    /// <returns>The fields that have a value.</returns>
    public static IReadOnlyDictionary<string, FieldValue> Read(
        IReadOnlyDictionary<string, object?>? given, ItemType type, Problems problems, IReadOnlySet<string>? reported = null)
    {
        foreach (var name in (given?.Keys ?? []).Where(name => !type.Fields.Any(field => field.Name == name)))
        {
            problems.Add(
                PlaceOf(name),
                $"The item type '{type.Name}' has no such field. It has: {string.Join(", ", type.Fields.Select(f => f.Name))}.");
        }

        var values = new Dictionary<string, FieldValue>();
        foreach (var field in type.Fields.Where(field => reported?.Contains(field.Name) != true))
        {
            var value = given?.GetValueOrDefault(field.Name);
            if (value is null || (value is string text && string.IsNullOrWhiteSpace(text)))
            {
                if (field.IsRequired)
                {
                    problems.Add(PlaceOf(field.Name), "Required.");
                }
            }
            else if (Read(value, field, problems) is { } read)
            {
                values[field.Name] = read;
            }
        }

        return values;
    }

    public static bool AreSame(IReadOnlyDictionary<string, FieldValue> one, IReadOnlyDictionary<string, FieldValue> other) =>
        one.Count == other.Count && one.All(field => other.TryGetValue(field.Key, out var value) && value == field.Value);

    private static string PlaceOf(string field) => $"fields.{field}";

    private static FieldValue? Read(object value, Field field, Problems problems)
    {
        var (read, problem) = field.Type switch
        {
            FieldType.String => ReadString(value),
            FieldType.Markdown => ReadMarkdown(value),
            FieldType.Enum => ReadEnum(value, field.Values),
            FieldType.Integer => ReadInteger(value, field.Min, field.Max),
            _ => throw new InvalidOperationException($"Unknown type of field: {field.Type}"),
        };
        if (problem is not null)
        {
            problems.Add(PlaceOf(field.Name), problem);
        }

        return read;
    }

    private static (FieldValue?, string?) ReadString(object value) => value switch
    {
        not string => (null, "Has to be a text."),
        string text when text.Any(c => c is '\n' or '\r' or '\u0085' or '\u2028' or '\u2029') => (null, "Has to be one line."),
        string text when HasControlCharacters(text) => (null, "Has characters that cannot be shown."),
        string text => (new TextValue(text), null),
    };

    private static (FieldValue?, string?) ReadMarkdown(object value) => value switch
    {
        not string => (null, "Has to be a text."),
        string text when HasControlCharacters(text) => (null, "Has characters that cannot be shown."),

        // How lines end is no change of the text.
        string text => (new MarkdownValue(LineEnd().Replace(text, "\n")), null),
    };

    private static (FieldValue?, string?) ReadEnum(object value, IReadOnlyList<string> values) =>
        value is string text && values.Contains(text)
            ? (new TextValue(text), null)
            : (null, $"Has to be one of: {string.Join(", ", values)}.");

    private static (FieldValue?, string?) ReadInteger(object value, long? min, long? max) => value switch
    {
        not long => (null, "Has to be a whole number."),
        long number when number < min => (null, $"Has to be at least {min}."),
        long number when number > max => (null, $"Has to be at most {max}."),
        long number => (new IntegerValue(number), null),
    };

    private static bool HasControlCharacters(string text) => text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'));

    // Also with several \r, so that none is left that would make another line end of it later.
    [GeneratedRegex(@"\r+\n")]
    private static partial Regex LineEnd();
}
