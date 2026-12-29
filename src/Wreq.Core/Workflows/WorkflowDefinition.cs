namespace Wreq.Core.Workflows;

public enum FieldType
{
    String,
    Markdown,
    Enum,
    Integer,
}

/// <summary>Item marks ordinary items; Document marks free-standing documents (for filtering and display only).</summary>
public enum ItemKind
{
    Item,
    Document,
}

/// <param name="Values">The allowed values of an enum field; empty for other types.</param>
/// <param name="Min">The smallest allowed value of an integer field, if any.</param>
/// <param name="Max">The largest allowed value of an integer field, if any.</param>
public sealed record FieldDefinition(
    string Name,
    FieldType Type,
    bool Required,
    IReadOnlyList<string> Values,
    long? Min = null,
    long? Max = null);

public sealed record ItemTypeDefinition(
    string Name,
    string Prefix,
    ItemKind Kind,
    IReadOnlyList<FieldDefinition> Fields,
    IReadOnlyList<string> Statuses,
    string InitialStatus);

/// <param name="Required">Every item of type <paramref name="From"/> needs at least one link of this type, from its creation on.</param>
public sealed record LinkTypeDefinition(string Name, string From, string To, bool SuspectOnChange, bool Required = false);

/// <summary>
/// The validated content of a workflow file: which item types (with their fields and statuses) and link types a
/// project uses. The version is not part of the file; the server assigns it when the file is uploaded.
/// Schema version 1 files are mapped onto the same model: their workflow-level statuses are given to every item type.
/// </summary>
public sealed record WorkflowDefinition(
    int SchemaVersion,
    string Name,
    IReadOnlyList<ItemTypeDefinition> ItemTypes,
    IReadOnlyList<LinkTypeDefinition> LinkTypes)
{
    public ItemTypeDefinition? FindItemType(string name) => ItemTypes.FirstOrDefault(t => t.Name == name);

    public LinkTypeDefinition? FindLinkType(string name) => LinkTypes.FirstOrDefault(t => t.Name == name);
}
