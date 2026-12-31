namespace Wreq.Core.Workflows;

/// <summary>What a workflow file declares. Everything is in the order of the file.</summary>
public sealed record WorkflowDefinition(string Name, IReadOnlyList<ItemType> ItemTypes, IReadOnlyList<LinkType> LinkTypes)
{
    /// <summary>A name starts with a lowercase letter, and a prefix has only uppercase ones, so they cannot be mixed up.</summary>
    public ItemType? FindItemType(string nameOrPrefix) =>
        ItemTypes.FirstOrDefault(type => type.Name == nameOrPrefix || type.Prefix == nameOrPrefix);

    public string DescribeMissingType(string nameOrPrefix) =>
        $"There is no item type '{nameOrPrefix}'. Possible: "
        + $"{string.Join(", ", ItemTypes.Select(type => $"{type.Name} ({type.Prefix})"))}.";
}

public enum ItemKind
{
    Item,
    Document,
}

public sealed record ItemType(
    string Name,
    ItemKind Kind,
    string Prefix,
    IReadOnlyList<Field> Fields,
    IReadOnlyList<string> Statuses,
    string InitialStatus);

public enum FieldType
{
    String,
    Markdown,
    Enum,
    Integer,
}

/// <param name="Values">The allowed values of an enum, otherwise empty.</param>
public sealed record Field(string Name, FieldType Type, bool IsRequired, IReadOnlyList<string> Values, long? Min, long? Max);

/// <param name="From">The item type that depends on the other one.</param>
/// <param name="IsRequired">Every item of the type <paramref name="From"/> needs at least one such link.</param>
public sealed record LinkType(string Name, string From, string To, bool SuspectOnChange, bool IsRequired);
