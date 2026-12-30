using Wreq.Core.Common;
using Wreq.Core.Items;
using Wreq.Core.Projects;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Core.Links;

public sealed class LinkService(
    ILinkRepository links,
    IItemRepository items,
    IProjectRepository projects,
    IWorkflowRepository workflows,
    ICurrentUser user,
    TimeProvider clock) : ILinkService
{
    public async Task<Result<Link>> CreateAsync(string projectKey, CreateLink request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var pinned = await PinnedWorkflow.LoadAsync(projects, workflows, projectKey, ct);
        if (!pinned.IsSuccess)
        {
            return pinned.Error!;
        }

        var errors = new List<ValidationError>();
        var linkType = string.IsNullOrWhiteSpace(request.Type) ? null : pinned.Value!.Workflow.FindLinkType(request.Type);
        if (linkType is null)
        {
            errors.Add(new("type", string.IsNullOrWhiteSpace(request.Type) ? "Required." : $"Unknown link type '{request.Type}'."));
        }

        if (request.From is { } f && request.To is { } t && f == t)
        {
            errors.Add(new("to", "An item cannot link to itself."));
            return Invalid(errors);
        }

        var from = await FindEndAsync(projectKey, request.From, "from", linkType?.From, linkType, errors, ct);
        var to = await FindEndAsync(projectKey, request.To, "to", linkType?.To, linkType, errors, ct);
        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        var link = new NewLink(
            Guid.NewGuid(), pinned.Value!.Project.Key, linkType!.Name, from!.Id, to!.Id, to.Version,
            clock.UtcNowMilliseconds(), user.User);
        if (!await links.TryAddAsync(link, ct))
        {
            return Error.Conflict("link.exists", $"A '{link.Type}' link from {from.Id} to {to.Id} already exists.");
        }

        return new Link(
            link.Id, link.Type, new LinkedItem(from.Id, from.Type, from.Version), new LinkedItem(to.Id, to.Type, to.Version),
            Suspect: false, link.ReviewedToVersion, link.CreatedAtUtc, link.CreatedBy);
    }

    public async Task<Result<Link>> GetAsync(string projectKey, Guid id, CancellationToken ct = default)
    {
        var pinned = await PinnedWorkflow.LoadAsync(projects, workflows, projectKey, ct);
        if (!pinned.IsSuccess)
        {
            return pinned.Error!;
        }

        var link = await links.GetAsync(projectKey, id, ct);
        return link is null ? LinkNotFound(projectKey, id) : ToLink(link, pinned.Value!.Workflow);
    }

    public async Task<Result<IReadOnlyList<Link>>> ListAsync(string projectKey, Guid? item, string? type, bool? suspect, CancellationToken ct = default)
    {
        var pinned = await PinnedWorkflow.LoadAsync(projects, workflows, projectKey, ct);
        if (!pinned.IsSuccess)
        {
            return pinned.Error!;
        }

        if (type is not null && pinned.Value!.Workflow.FindLinkType(type) is null)
        {
            return Error.Validation("links.invalidQuery", "The search is not valid.", [new ValidationError("type", $"Unknown link type '{type}'.")]);
        }

        var found = await links.ListAsync(projectKey, item, type, ct);
        IReadOnlyList<Link> result =
            [.. found.Select(l => ToLink(l, pinned.Value!.Workflow)).Where(l => suspect is null || l.Suspect == suspect)];
        return Result<IReadOnlyList<Link>>.Success(result);
    }

    public async Task<Result<Link>> ReviewAsync(string projectKey, Guid id, int? version, CancellationToken ct = default)
    {
        if (version is not { } reviewed)
        {
            return Invalid([new("version", "Required.")]);
        }

        var pinned = await PinnedWorkflow.LoadAsync(projects, workflows, projectKey, ct);
        if (!pinned.IsSuccess)
        {
            return pinned.Error!;
        }

        var link = await links.GetAsync(projectKey, id, ct);
        if (link is null)
        {
            return LinkNotFound(projectKey, id);
        }

        var workflow = pinned.Value!.Workflow;
        var target = await items.GetAsync(projectKey, link.To.Id, ct)
            ?? throw new InvalidOperationException($"Link {id} points to item {link.To.Id}, which does not exist.");
        if (target.Version != reviewed)
        {
            return Error.Conflict("link.staleReview",
                $"The review is of version {reviewed}, but item {target.Id} is at version {target.Version}. Read it again and retry.");
        }

        // A new version is overwritten until it leaves its initial status, so the link would not turn suspect again. An item
        // that is back in its initial status is refused too: it was put there to be changed.
        var initialStatus = workflow.FindItemType(target.Type)!.InitialStatus;
        if (target.Status == initialStatus)
        {
            return Error.Conflict("link.targetNotReady",
                $"Item {target.Id} is '{initialStatus}', so it is still being written. Review the link once the item has another status.");
        }

        var now = clock.UtcNowMilliseconds();
        if (!await links.SetReviewedAsync(projectKey, id, reviewed, initialStatus, now, user.User, ct))
        {
            return Error.Conflict("link.concurrentUpdate", $"Link {id} or its target was changed by another request. Read them again and retry.");
        }

        return ToLink(
            link with
            {
                To = link.To with { CurrentVersion = reviewed },
                ReviewedToVersion = reviewed,
                ReviewedAtUtc = now,
                ReviewedBy = user.User,
            },
            workflow);
    }

    public async Task<Result<bool>> RemoveAsync(string projectKey, Guid id, CancellationToken ct = default)
    {
        var pinned = await PinnedWorkflow.LoadAsync(projects, workflows, projectKey, ct);
        if (!pinned.IsSuccess)
        {
            return pinned.Error!;
        }

        var link = await links.GetAsync(projectKey, id, ct);
        if (link is null)
        {
            return LinkNotFound(projectKey, id);
        }

        var linkType = pinned.Value!.Workflow.FindLinkType(link.Type);
        return await links.RemoveAsync(projectKey, id, linkType?.Required ?? false, clock.UtcNowMilliseconds(), user.User, ct) switch
        {
            LinkRemoval.Removed => true,
            LinkRemoval.LastOne => Error.Conflict("link.required",
                $"Every {link.From.Type} needs a '{link.Type}' link, and this is the last one of item {link.From.Id}. Add another one first."),
            _ => LinkNotFound(projectKey, id),
        };
    }

    // Looks up one end of a new link and checks its type matches the link type's end.
    private async Task<StoredItem?> FindEndAsync(
        string projectKey,
        Guid? id,
        string path,
        string? expectedType,
        LinkTypeDefinition? linkType,
        List<ValidationError> errors,
        CancellationToken ct)
    {
        if (id is null)
        {
            errors.Add(new(path, "Required."));
            return null;
        }

        var item = await items.GetAsync(projectKey, id.Value, ct);
        if (item is null)
        {
            errors.Add(new(path, $"Item {id} does not exist in project '{projectKey}'."));
            return null;
        }

        if (expectedType is not null && item.Type != expectedType)
        {
            errors.Add(new(path, $"A '{linkType!.Name}' link goes {path} {expectedType}, not {item.Type}."));
            return null;
        }

        return item;
    }

    private static Link ToLink(StoredLink link, WorkflowDefinition workflow)
    {
        var suspectOnChange = workflow.FindLinkType(link.Type)?.SuspectOnChange ?? false;
        return new Link(
            link.Id,
            link.Type,
            new LinkedItem(link.From.Id, link.From.Type, link.From.CurrentVersion),
            new LinkedItem(link.To.Id, link.To.Type, link.To.CurrentVersion),
            suspectOnChange && link.To.CurrentVersion > link.ReviewedToVersion,
            link.ReviewedToVersion,
            link.CreatedAtUtc,
            link.CreatedBy,
            link.ReviewedAtUtc,
            link.ReviewedBy);
    }

    private static Error Invalid(List<ValidationError> errors) => Error.Validation("link.invalid", "The link is not valid.", errors);

    private static Error LinkNotFound(string projectKey, Guid id) =>
        Error.NotFound("link.notFound", $"Link {id} does not exist in project '{projectKey}'.");
}
