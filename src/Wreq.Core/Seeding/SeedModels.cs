namespace Wreq.Core.Seeding;

/// <summary>A parsed seed file: one project with its items and the links between them.</summary>
public sealed record SeedDefinition(
    SeedProject Project,
    SeedWorkflow Workflow,
    IReadOnlyList<SeedItem> Items,
    IReadOnlyList<SeedLink> Links);

public sealed record SeedProject(string Key, string Name);

/// <summary>The stored workflow to pin the project to: <see cref="Name"/>, and <see cref="Version"/> or the latest one.</summary>
public sealed record SeedWorkflow(string Name, int? Version);

/// <param name="Id">A name for the item inside the seed file only, so links can refer to it (e.g. <c>REQ-1</c>). It is not stored.</param>
/// <param name="Fields">Field values as written in the file: strings, or lists and maps, which the item service rejects.</param>
public sealed record SeedItem(string Id, string Type, string? Path, IReadOnlyDictionary<string, object?> Fields);

/// <param name="From">The seed id of the item the link starts at.</param>
/// <param name="To">The seed id of the item the link points to.</param>
public sealed record SeedLink(string Type, string From, string To);

/// <param name="ProjectCreated">False when the project already existed, empty and pinned to the same workflow.</param>
public sealed record SeedResult(
    string ProjectKey,
    string WorkflowName,
    int WorkflowVersion,
    bool ProjectCreated,
    int Items,
    int Links);
