namespace Wreq.Core.Workflows;

/// <summary>What a workflow file declares. Everything is in the order of the file.</summary>
public sealed record WorkflowDefinition(string Name, IReadOnlyList<ItemType> ItemTypes, IReadOnlyList<LinkType> LinkTypes)
{
    /// <summary>A name starts with a lowercase letter, and a prefix has only uppercase ones, so they cannot be mixed up.</summary>
    public ItemType? FindItemType(string nameOrPrefix) =>
        ItemTypes.FirstOrDefault(type => type.Name == nameOrPrefix || type.Prefix == nameOrPrefix);

    public LinkType? FindLinkType(string name) => LinkTypes.FirstOrDefault(type => type.Name == name);

    public string DescribeMissingLinkType(string name) => LinkTypes.Count == 0
        ? $"There is no link type '{name}'. The workflow has none."
        : $"There is no link type '{name}'. Possible: "
            + $"{string.Join(", ", LinkTypes.Select(type => $"{type.Name} (from {type.From} to {type.To})"))}.";

    public string DescribeMissingType(string nameOrPrefix) =>
        $"There is no item type '{nameOrPrefix}'. Possible: "
        + $"{string.Join(", ", ItemTypes.Select(type => $"{type.Name} ({type.Prefix})"))}.";
}

public enum ItemKind
{
    Item,
    Document,
}

/// <param name="ObsoleteStatuses">Those that say that an item no longer counts. Only then can it be removed.</param>
public sealed record ItemType(
    string Name,
    ItemKind Kind,
    string Prefix,
    IReadOnlyList<Field> Fields,
    IReadOnlyList<string> Statuses,
    string InitialStatus,
    IReadOnlyList<string> ObsoleteStatuses)
{
    /// <summary>The field that every item type has: a required string.</summary>
    public const string TitleField = "title";

    /// <summary>The number of an item for people, such as <c>REQ-42</c>. It is no id.</summary>
    public string NumberOf(int number) => $"{Prefix}-{number}";
}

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
