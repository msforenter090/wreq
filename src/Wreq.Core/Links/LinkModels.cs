namespace Wreq.Core.Links;

/// <summary>One end of a stored link: the item's public id, its type and its current version.</summary>
public sealed record LinkEnd(Guid Id, string Type, int CurrentVersion);

/// <summary>An active (not removed) link as the data provider returns it.</summary>
/// <param name="ReviewedToVersion">The version of the target the link was last checked against; set to the target's version when the link is made.</param>
public sealed record StoredLink(
    Guid Id,
    string ProjectKey,
    string Type,
    LinkEnd From,
    LinkEnd To,
    int ReviewedToVersion,
    DateTime CreatedAtUtc,
    string CreatedBy);

/// <summary>A link to store. The items are given by their public ids and must be in the project.</summary>
public sealed record NewLink(
    Guid Id,
    string ProjectKey,
    string Type,
    Guid From,
    Guid To,
    int ReviewedToVersion,
    DateTime CreatedAtUtc,
    string CreatedBy);

/// <summary>What came of removing a link.</summary>
public enum LinkRemoval
{
    Removed,

    /// <summary>There is no such active link.</summary>
    NotFound,

    /// <summary>Not removed: it is the last active link of its type from its item, and one has to stay.</summary>
    LastOne,
}

/// <param name="Type">The link type, e.g. <c>verifies</c>.</param>
public sealed record CreateLink(string Type, Guid? From, Guid? To);

public sealed record LinkedItem(Guid Id, string Type);

/// <summary>A link as the API shows it.</summary>
/// <param name="Suspect">
/// True when the link type has <c>suspectOnChange</c> and the target changed after the link was last reviewed.
/// </param>
public sealed record Link(Guid Id, string Type, LinkedItem From, LinkedItem To, bool Suspect, DateTime CreatedAtUtc, string CreatedBy);
