using System.Text;
using Wreq.Core.Common;

namespace Wreq.Core.Items;

/// <summary>
/// A virtual location of an item, used only for search and filtering (items are not stored there).
/// Written as <c>~/requirements/functional</c>, where <c>~</c> is the project root; stored as <c>/requirements/functional</c>.
/// Segments use only <c>A-Z a-z 0-9 . _ -</c> and do not start with <c>-</c>; paths are case-sensitive and normalised
/// like Unix paths (<c>//</c> becomes <c>/</c>, no trailing <c>/</c>, <c>.</c> is removed, <c>..</c> goes up, never above <c>~</c>).
/// </summary>
public sealed record ItemPath
{
    public const int MaxSegmentLength = 255;

    public const int MaxLength = 4096;

    public static readonly ItemPath Root = new("/");

    private ItemPath(string value) => Value = value;

    /// <summary>The stored form: <c>/</c> for the root, otherwise <c>/a/b</c>.</summary>
    public string Value { get; }

    public bool IsRoot => Value == "/";

    /// <summary>The form users see: <c>~</c> or <c>~/a/b</c>.</summary>
    public override string ToString() => IsRoot ? "~" : "~" + Value;

    /// <summary>Rebuilds a path read from the database, where it was stored already normalised.</summary>
    public static ItemPath FromStored(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        return new ItemPath(value);
    }

    /// <param name="errorPath">Where a problem is reported, e.g. <c>path</c>.</param>
    public static Result<ItemPath> Parse(string? text, string errorPath = "path")
    {
        if (string.IsNullOrEmpty(text))
        {
            return Invalid(errorPath, "Required; use ~ for the project root.");
        }

        if (text.Length > MaxLength)
        {
            return Invalid(errorPath, $"At most {MaxLength} characters.");
        }

        if (text != "~" && !text.StartsWith("~/", StringComparison.Ordinal))
        {
            return Invalid(errorPath, "A path starts with ~/ (or is ~, the project root).");
        }

        var segments = new List<string>();
        foreach (var segment in text[1..].Split('/'))
        {
            switch (segment)
            {
                case "" or ".":
                    continue;
                case "..":
                    if (segments.Count > 0)
                    {
                        segments.RemoveAt(segments.Count - 1);
                    }

                    continue;
            }

            if (segment.Length > MaxSegmentLength)
            {
                return Invalid(errorPath, $"Each segment has at most {MaxSegmentLength} characters.");
            }

            if (segment[0] == '-')
            {
                return Invalid(errorPath, $"Segment '{segment}' starts with '-'.");
            }

            if (!segment.All(IsAllowed))
            {
                return Invalid(errorPath, $"Segment '{segment}' may only contain A-Z a-z 0-9 . _ -");
            }

            segments.Add(segment);
        }

        var value = new StringBuilder();
        foreach (var segment in segments)
        {
            value.Append('/').Append(segment);
        }

        return new ItemPath(segments.Count == 0 ? "/" : value.ToString());
    }

    /// <summary>True when <paramref name="other"/> is this path or lies below it, segment by segment (<c>~/req</c> does not contain <c>~/requirements</c>).</summary>
    public bool Contains(ItemPath other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return IsRoot || other.Value == Value || other.Value.StartsWith(Value + "/", StringComparison.Ordinal);
    }

    private static bool IsAllowed(char c) => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-';

    private static Result<ItemPath> Invalid(string path, string message) =>
        Error.Validation("path.invalid", "The path is not valid.", [new ValidationError(path, message)]);
}
