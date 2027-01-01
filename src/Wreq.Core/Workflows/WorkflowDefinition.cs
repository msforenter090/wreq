namespace Wreq.Core.Workflows;

/// <summary>What a workflow file declares. Everything is in the order of the file.</summary>
public sealed record WorkflowDefinition(
    string Name, IReadOnlyList<Role> Roles, Flow Flow, IReadOnlyList<ItemType> ItemTypes, IReadOnlyList<LinkType> LinkTypes)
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

    /// <summary>
    /// The names of the item types and link types that are not the same in both, or only in one of them. Without any, everything that
    /// is stored with one of the two also fits the other.
    /// </summary>
    public IReadOnlyList<string> FindOtherTypes(WorkflowDefinition other) =>
    [
        .. Differing(ItemTypes, other.ItemTypes, type => type.Name, (one, two) => one.IsSameAs(two)),
        .. Differing(LinkTypes, other.LinkTypes, type => type.Name, (one, two) => one == two),
    ];

    private static IEnumerable<string> Differing<T>(
        IReadOnlyList<T> ours, IReadOnlyList<T> theirs, Func<T, string> nameOf, Func<T, T, bool> areSame) =>
        ours.Concat(theirs).Select(nameOf).Distinct().Where(name =>
            ours.FirstOrDefault(type => nameOf(type) == name) is not { } one
            || theirs.FirstOrDefault(type => nameOf(type) == name) is not { } two
            || !areSame(one, two));
}

public enum ItemKind
{
    Item,
    Document,
}

public sealed record ItemType(string Name, ItemKind Kind, string Prefix, IReadOnlyList<Field> Fields)
{
    /// <summary>The field that every item type has: a required string.</summary>
    public const string TitleField = "title";

    /// <summary>The number of an item for people, such as <c>REQ-42</c>. It is no id.</summary>
    public string NumberOf(int number) => $"{Prefix}-{number}";

    /// <summary>Two records with lists are only equal when the lists are the same objects.</summary>
    public bool IsSameAs(ItemType other) =>
        (Name, Kind, Prefix, Fields.Count) == (other.Name, other.Kind, other.Prefix, other.Fields.Count)
        && Fields.Zip(other.Fields).All(pair =>
            pair.First with { Values = [] } == pair.Second with { Values = [] } && pair.First.Values.SequenceEqual(pair.Second.Values));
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
