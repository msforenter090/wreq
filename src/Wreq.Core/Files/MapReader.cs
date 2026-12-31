using System.Globalization;

namespace Wreq.Core.Files;

/// <summary>
/// Reads the keys of one map, and notes every problem with its path. A key that nobody asked for is a problem too, because it is
/// probably a typing mistake: see <see cref="RefuseUnknownKeys"/>.
/// </summary>
public sealed class MapReader(DataMap map, string path, Problems problems)
{
    private readonly HashSet<string> _known = [];

    /// <summary>Starts with a node that should be a map. Null, with a problem, when it is something else.</summary>
    public static MapReader? For(DataNode node, string path, Problems problems)
    {
        if (node is DataMap map)
        {
            return new MapReader(map, path, problems);
        }

        problems.Add(path.Length == 0 ? "yaml" : path, "Has to be a map, with a key and a value on each line.");
        return null;
    }

    public string PathOf(string key) => path.Length == 0 ? key : $"{path}.{key}";

    public bool Has(string key)
    {
        _known.Add(key);
        return map.Find(key) is not (null or DataText { IsNothing: true });
    }

    public string? Text(string key, bool isRequired = false)
    {
        switch (Find(key, isRequired))
        {
            case null:
                return null;
            case DataText text:
                return text.Value;
            default:
                problems.Add(PathOf(key), "Has to be a single value.");
                return null;
        }
    }

    public bool Flag(string key)
    {
        switch (Text(key))
        {
            case null or "false":
                return false;
            case "true":
                return true;
            default:
                problems.Add(PathOf(key), "Has to be true or false.");
                return false;
        }
    }

    public long? Number(string key)
    {
        if (Text(key) is not { } text)
        {
            return null;
        }

        if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
        {
            return number;
        }

        problems.Add(PathOf(key), "Has to be a whole number.");
        return null;
    }

    /// <summary>A map that is the value of a key. Null when there is no such map.</summary>
    public MapReader? Map(string key, bool isRequired = false) =>
        Find(key, isRequired) is { } node ? For(node, PathOf(key), problems) : null;

    /// <summary>What is in a list, each with its path. Null when there is no such list.</summary>
    public IReadOnlyList<(string Path, DataNode Value)>? List(string key, bool isRequired = false)
    {
        switch (Find(key, isRequired))
        {
            case null:
                return null;
            case DataList list:
                return [.. list.Items.Select((item, i) => ($"{PathOf(key)}[{i}]", item))];
            default:
                problems.Add(PathOf(key), "Has to be a list, with a - before each entry.");
                return null;
        }
    }

    /// <summary>The entries whose keys were not asked for. They are no mistake where any key is possible.</summary>
    public IReadOnlyList<KeyValuePair<string, DataNode>> Others() =>
        [.. map.Entries.Where(entry => !_known.Contains(entry.Key))];

    /// <summary>The entries of a map that is the value of a key, each with its path. Null when there is no such map.</summary>
    public IReadOnlyList<(string Key, string Path, DataNode Value)>? Entries(string key, bool isRequired = false)
    {
        if (Find(key, isRequired) is not { } node)
        {
            return null;
        }

        if (node is DataMap entries)
        {
            return [.. entries.Entries.Select(entry => (entry.Key, $"{PathOf(key)}.{entry.Key}", entry.Value))];
        }

        problems.Add(PathOf(key), "Has to be a map, with a key and a value on each line.");
        return null;
    }

    /// <summary>A list of single values. Null when there is no such list.</summary>
    public IReadOnlyList<string>? Texts(string key, bool isRequired = false)
    {
        switch (Find(key, isRequired))
        {
            case null:
                return null;
            case DataList list when list.Items.All(item => item is DataText { IsNothing: false }):
                return [.. list.Items.Cast<DataText>().Select(item => item.Value)];
            default:
                problems.Add(PathOf(key), "Has to be a list of single values, such as [a, b].");
                return null;
        }
    }

    public void RefuseUnknownKeys()
    {
        foreach (var (key, _) in Others())
        {
            problems.Add(PathOf(key), $"Unknown key. Possible here: {string.Join(", ", _known)}.");
        }
    }

    private DataNode? Find(string key, bool isRequired)
    {
        if (Has(key))
        {
            return map.Find(key);
        }

        if (isRequired)
        {
            problems.Add(PathOf(key), "Required.");
        }

        return null;
    }
}
