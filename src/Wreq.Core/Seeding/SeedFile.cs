using Wreq.Core.Files;

namespace Wreq.Core.Seeding;

/// <summary>What a seed file says, before anything is compared with the workflow.</summary>
/// <param name="WorkflowVersion">Null for the latest one.</param>
public sealed record SeedFile(
    string? ProjectKey,
    string? ProjectName,
    string? WorkflowName,
    int? WorkflowVersion,
    IReadOnlyList<SeedFileItem> Items,
    IReadOnlyList<SeedFileLink> Links);

/// <param name="Id">Such as <c>REQ-6</c>. It becomes the number of the item.</param>
/// <param name="Type">The name of the type, or its prefix.</param>
/// <param name="Status">Null for the initial one.</param>
/// <param name="Fields">Every other key of the item.</param>
public sealed record SeedFileItem(
    SeedId Id, string Type, string? Path, string? Status, IReadOnlyList<KeyValuePair<string, DataNode>> Fields);

/// <param name="From">The id of an item in the same file.</param>
public sealed record SeedFileLink(string Type, string From, string To);

public sealed record SeedId(string Prefix, int Number)
{
    public override string ToString() => $"{Prefix}-{Number}";
}
