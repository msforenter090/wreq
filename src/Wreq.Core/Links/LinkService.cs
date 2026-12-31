using Wreq.Core.Projects;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Core.Links;

public interface ILinkService
{
    /// <param name="conditions">Names and values of <c>type</c>, <c>item</c> and <c>suspect</c>. All have to hold.</param>
    Task<Result<IReadOnlyList<TypedLink>>> SearchAsync(
        string projectKey, IReadOnlyList<KeyValuePair<string, string>> conditions, CancellationToken ct);

    Task<Result<TypedLink>> GetAsync(string projectKey, string id, CancellationToken ct);

    /// <param name="from">The id of the item that depends on the other one.</param>
    Task<Result<TypedLink>> CreateAsync(
        string projectKey, string? type, string? from, string? to, User author, CancellationToken ct);

    Task<Result> RemoveAsync(string projectKey, string id, User author, CancellationToken ct);

    /// <summary>Says that the link fits the target as it is now.</summary>
    /// <param name="version">The version of the target that was checked.</param>
    Task<Result<TypedLink>> ReviewAsync(string projectKey, string id, int? version, User author, CancellationToken ct);
}

public sealed class LinkService(ProjectLoader projects, ILinkRepository links, TimeProvider time) : ILinkService
{
    public async Task<Result<IReadOnlyList<TypedLink>>> SearchAsync(
        string projectKey, IReadOnlyList<KeyValuePair<string, string>> conditions, CancellationToken ct)
    {
        var loaded = await projects.LoadAsync(projectKey, ct);
        if (!loaded.IsSuccess)
        {
            return loaded.Error;
        }

        var (project, workflow) = loaded.Value;
        var problems = new Problems();
        var seen = new HashSet<string>();
        (string? type, int? itemId, bool? isSuspect) = (null, null, null);
        foreach (var (name, value) in conditions)
        {
            if (!seen.Add(name))
            {
                problems.Add(name, "Can be given only once.");
                continue;
            }

            switch (name)
            {
                case "type":
                    type = value;
                    if (workflow.FindLinkType(value) is null)
                    {
                        problems.Add(name, workflow.DescribeMissingLinkType(value));
                    }

                    break;
                case "item":
                    itemId = (await FindEndAsync(project, value, ct))?.ItemId;
                    if (itemId is null)
                    {
                        problems.Add(name, NoSuchItem(value));
                    }

                    break;
                case "suspect":
                    isSuspect = value switch { "true" => true, "false" => false, _ => null };
                    if (isSuspect is null)
                    {
                        problems.Add(name, "Has to be true or false.");
                    }

                    break;
                default:
                    problems.Add(name, "Unknown condition. Possible: type, item, suspect.");
                    break;
            }
        }

        if (problems.Any)
        {
            return problems.ToError("links.invalidQuery", "The search is not valid.");
        }

        var found = await links.ListAsync(project.Id, type, itemId, ct);
        return found
            .Select(link => TypedLink.From(link, workflow))
            .Where(link => isSuspect is null || link.IsSuspect == isSuspect)
            .ToList();
    }

    public async Task<Result<TypedLink>> GetAsync(string projectKey, string id, CancellationToken ct)
    {
        var loaded = await projects.LoadAsync(projectKey, ct);
        if (!loaded.IsSuccess)
        {
            return loaded.Error;
        }

        var (project, workflow) = loaded.Value;
        return Guid.TryParse(id, out var publicId) && await links.FindAsync(project.Id, publicId, ct) is { } link
            ? TypedLink.From(link, workflow)
            : NotFound(projectKey, id);
    }

    public async Task<Result<TypedLink>> CreateAsync(
        string projectKey, string? type, string? from, string? to, User author, CancellationToken ct)
    {
        var loaded = await projects.LoadAsync(projectKey, ct);
        if (!loaded.IsSuccess)
        {
            return loaded.Error;
        }

        var (project, workflow) = loaded.Value;
        var problems = new Problems();
        var linkType = type is null ? null : workflow.FindLinkType(type);
        if (linkType is null)
        {
            problems.Add("type", type is null ? "Required." : workflow.DescribeMissingLinkType(type));
        }

        var fromEnd = await ReadEndAsync("from", from);
        var toEnd = await ReadEndAsync("to", to);
        if (fromEnd is not null && fromEnd.ItemId == toEnd?.ItemId)
        {
            problems.Add("to", "An item cannot link to itself.");
        }
        else if (linkType is not null)
        {
            CheckType("from", fromEnd, linkType.From);
            CheckType("to", toEnd, linkType.To);
        }

        if (problems.Any)
        {
            return problems.ToError("link.invalid", "The link was not stored.");
        }

        // When the target gets a new version before the link is stored, the link is suspect at once. That is right: the author has
        // not seen that version.
        var added = new NewLink(
            Guid.NewGuid(), linkType!.Name, fromEnd!.ItemId, toEnd!.ItemId, toEnd.Version, time.UtcNow(), author.Id);
        var (id, exists) = await links.AddAsync(added, ct);
        if (id is null)
        {
            return exists
                ? new Error(ErrorKind.Conflict, "link.exists", $"There is already a link '{linkType.Name}' between these two items.")
                : ProjectLoader.NotFound(projectKey);
        }

        return TypedLink.From(
            new Link(
                id.Value,
                added.PublicId,
                added.Type,
                fromEnd,
                toEnd,
                added.ReviewedVersion,
                added.CreatedAtUtc,
                UserRef.To(author),
                ReviewedAtUtc: null,
                ReviewedBy: null),
            workflow);

        async Task<LinkEnd?> ReadEndAsync(string place, string? itemId)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                problems.Add(place, "Required.");
                return null;
            }

            var end = await FindEndAsync(project, itemId, ct);
            if (end is null)
            {
                problems.Add(place, NoSuchItem(itemId));
            }

            return end;
        }

        void CheckType(string place, LinkEnd? end, string expected)
        {
            if (end is not null && end.Type != expected)
            {
                problems.Add(place, WrongType(expected, end, workflow));
            }
        }
    }

    public async Task<Result> RemoveAsync(string projectKey, string id, User author, CancellationToken ct)
    {
        var found = await GetAsync(projectKey, id, ct);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var link = found.Value;
        var removal = await links.RemoveAsync(
            new RemovedLink(link.Link.Id, link.Type.IsRequired, time.UtcNow(), author.Id), ct);
        return removal switch
        {
            LinkRemoval.Removed => Result.Success,
            LinkRemoval.NotFound => NotFound(projectKey, id),
            LinkRemoval.IsLastRequired => new Error(
                ErrorKind.Conflict,
                "link.required",
                $"This is the last link '{link.Type.Name}' of {link.FromNumber}, and it needs one. Add another one first."),
            _ => throw new InvalidOperationException($"Unknown result: {removal}"),
        };
    }

    public async Task<Result<TypedLink>> ReviewAsync(
        string projectKey, string id, int? version, User author, CancellationToken ct)
    {
        var found = await GetAsync(projectKey, id, ct);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var typed = found.Value;
        var target = typed.Link.To;
        if (version is null)
        {
            var problems = new Problems();
            problems.Add("version", "Required. It is the version of the target that was checked.");
            return problems.ToError("link.invalid", "The review was not stored.");
        }

        if (version != target.Version)
        {
            return new Error(
                ErrorKind.Conflict,
                "link.staleReview",
                $"{typed.ToNumber} is at version {target.Version}, and the review is about version {version}. Read it again first.");
        }

        if (target.Status == typed.ToType.InitialStatus)
        {
            return new Error(
                ErrorKind.Conflict,
                "link.targetNotReady",
                $"{typed.ToNumber} has the status '{target.Status}', so it is still being changed. Review the link after that.");
        }

        var review = new ReviewedLink(typed.Link.Id, target.ItemId, target.Revision, target.Version, time.UtcNow(), author.Id);
        return await links.ReviewAsync(review, ct)
            ? typed with
            {
                Link = typed.Link with
                {
                    ReviewedVersion = review.Version,
                    ReviewedAtUtc = review.ReviewedAtUtc,
                    ReviewedBy = UserRef.To(author),
                },
            }
            : new Error(
                ErrorKind.Conflict,
                "link.concurrentUpdate",
                $"The link or {typed.ToNumber} was changed at the same moment. Read them again, then decide.");
    }

    internal static string NoSuchItem(string? id) => $"There is no item '{id}' in this project.";

    internal static string WrongType(string expected, LinkEnd end, WorkflowDefinition workflow) =>
        $"Has to be of the type '{expected}', but {workflow.FindItemType(end.Type)!.NumberOf(end.Number)} is of the type '{end.Type}'.";

    private static Error NotFound(string projectKey, string id) =>
        new(ErrorKind.NotFound, "link.notFound", $"There is no link '{id}' in the project '{projectKey}'.");

    private async Task<LinkEnd?> FindEndAsync(Project project, string id, CancellationToken ct) =>
        Guid.TryParse(id, out var publicId)
            ? (await links.FindEndsAsync(project.Id, [publicId], ct)).SingleOrDefault()
            : null;
}
