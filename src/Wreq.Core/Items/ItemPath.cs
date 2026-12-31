using System.Text.RegularExpressions;

namespace Wreq.Core.Items;

/// <summary>The virtual place of an item, such as <c>~/functional/items</c>. Nothing has to exist there.</summary>
public static partial class ItemPath
{
    public const string Root = "~";

    private const int MaxPartLength = 255;
    private const int MaxLength = 4096;

    /// <summary>Checks a path, and brings it into the one form in which it is stored.</summary>
    /// <returns>Null, with a problem at the place, when it is not valid.</returns>
    public static string? Read(string text, string place, Problems problems)
    {
        if (text != Root && !text.StartsWith("~/", StringComparison.Ordinal))
        {
            problems.Add(place, "A path starts with ~/, or is ~, the root of the project.");
            return null;
        }

        var parts = new List<string>();
        foreach (var part in text.Split('/').Skip(1))
        {
            switch (part)
            {
                case "" or ".":
                    break;
                case "..":
                    // Above the root there is nothing, so it stays there, as in Unix.
                    if (parts.Count > 0)
                    {
                        parts.RemoveAt(parts.Count - 1);
                    }

                    break;
                default:
                    if (!Part().IsMatch(part))
                    {
                        problems.Add(
                            place,
                            "The parts of a path can only have the letters A-Z and a-z, digits, and . _ - but do not start with -.");
                        return null;
                    }

                    if (part.Length > MaxPartLength)
                    {
                        problems.Add(place, $"One part of a path can have at most {MaxPartLength} characters.");
                        return null;
                    }

                    parts.Add(part);
                    break;
            }
        }

        var path = string.Join('/', parts.Prepend(Root));
        if (path.Length > MaxLength)
        {
            problems.Add(place, $"A path can have at most {MaxLength} characters.");
            return null;
        }

        return path;
    }

    [GeneratedRegex(@"\A[A-Za-z0-9._][A-Za-z0-9._-]*\z")]
    private static partial Regex Part();
}
