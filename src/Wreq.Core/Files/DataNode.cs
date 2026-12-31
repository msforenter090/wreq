namespace Wreq.Core.Files;

/// <summary>A part of a YAML file, without anything that only YAML knows. Lines start at 1.</summary>
public abstract record DataNode(int Line);

/// <param name="IsNothing">The value was left out, or is <c>null</c>.</param>
public sealed record DataText(int Line, string Value, bool IsNothing) : DataNode(Line);

public sealed record DataList(int Line, IReadOnlyList<DataNode> Items) : DataNode(Line);

/// <summary>Keys with their values, in the order of the file.</summary>
public sealed record DataMap(int Line, IReadOnlyList<KeyValuePair<string, DataNode>> Entries) : DataNode(Line)
{
    public DataNode? Find(string key)
    {
        foreach (var (name, value) in Entries)
        {
            if (name == key)
            {
                return value;
            }
        }

        return null;
    }
}

/// <summary>Why a file is no valid YAML.</summary>
public sealed class DataFormatException(string message) : Exception(message);

public interface IYamlReader
{
    /// <exception cref="DataFormatException">The text is no YAML. The message says where.</exception>
    DataNode Read(string text);
}
