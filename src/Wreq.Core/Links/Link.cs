using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Core.Links;

/// <summary>A link that was not removed. It goes from the item that depends to the one it depends on.</summary>
/// <param name="Id">The key in the database. It never leaves the server.</param>
/// <param name="ReviewedVersion">The version of the target that the link is known to fit.</param>
/// <param name="ReviewedAtUtc">Null when nobody has reviewed the link since it was made.</param>
public sealed record Link(
    int Id,
    Guid PublicId,
    string Type,
    LinkEnd From,
    LinkEnd To,
    int ReviewedVersion,
    DateTime CreatedAtUtc,
    UserRef CreatedBy,
    DateTime? ReviewedAtUtc,
    UserRef? ReviewedBy);

/// <summary>One of the two items of a link, with its current version.</summary>
public sealed record LinkEnd(
    int ItemId, Guid PublicId, string Type, int Number, string Title, int Version, string Status, int Revision)
{
    /// <summary>The current version is still being written or reviewed.</summary>
    public bool IsBeingChanged => Status is ItemStatus.Draft or ItemStatus.InReview;
}

/// <summary>A link together with what the workflow says about it.</summary>
public sealed record TypedLink(Link Link, LinkType Type, ItemType FromType, ItemType ToType)
{
    public string FromNumber => FromType.NumberOf(Link.From.Number);

    public string ToNumber => ToType.NumberOf(Link.To.Number);

    /// <summary>The target has got a new version since the last review, so the link may not fit any more. It is never stored.</summary>
    public bool IsSuspect => Type.SuspectOnChange && Link.To.Version > Link.ReviewedVersion;

    /// <summary>The types of a stored link always exist, because a project never changes its item types and link types.</summary>
    public static TypedLink From(Link link, WorkflowDefinition workflow)
    {
        var type = workflow.FindLinkType(link.Type)!;
        return new(link, type, workflow.FindItemType(type.From)!, workflow.FindItemType(type.To)!);
    }
}
