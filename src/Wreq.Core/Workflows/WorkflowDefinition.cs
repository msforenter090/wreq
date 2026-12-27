namespace Wreq.Core.Workflows;

public enum FieldType
{
    String,
    Markdown,
    Enum,
}

public sealed record FieldDefinition(string Name, FieldType Type, bool Required, IReadOnlyList<string> Values);

public sealed record ItemTypeDefinition(string Name, string Prefix, IReadOnlyList<FieldDefinition> Fields);

public sealed record LinkTypeDefinition(string Name, string From, string To, bool SuspectOnChange);

/// <summary>
/// The validated content of a workflow file: which item types, fields, link types and statuses a project uses.
/// The version is not part of the file; the server assigns it when the file is uploaded.
/// </summary>
public sealed record WorkflowDefinition(
    int SchemaVersion,
    string Name,
    IReadOnlyList<ItemTypeDefinition> ItemTypes,
    IReadOnlyList<LinkTypeDefinition> LinkTypes,
    IReadOnlyList<string> Statuses,
    string InitialStatus)
{
    public ItemTypeDefinition? FindItemType(string name) => ItemTypes.FirstOrDefault(t => t.Name == name);

    public LinkTypeDefinition? FindLinkType(string name) => LinkTypes.FirstOrDefault(t => t.Name == name);
}
