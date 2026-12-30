using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Wreq.Core.Common;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;

namespace Wreq.Api.Mcp;

/// <summary>
/// What an AI agent can call. The tools only read. Like the endpoints they only call services; <see cref="McpText"/> writes the answers.
/// An expected failure is an answer too, marked as an error, that says what the agent can do about it. Only a bug throws: the SDK logs
/// it and tells the agent nothing but the name of the tool.
/// </summary>
[McpServerToolType]
public sealed class WreqTools(IProjectService projects, IItemService items, ILinkService links)
{
    /// <summary>A longer list costs the agent more than it helps; it is told how many there are and can narrow the search.</summary>
    public const int MaxListed = 50;

    private const string ProjectKey = "The project's key, e.g. WREQ; list_projects gives the keys.";

    [McpServerTool(Name = "list_projects", Title = "List projects", ReadOnly = true, OpenWorld = false)]
    [Description("Lists all projects in wreq with their key, name and workflow. The other tools need the key.")]
    public Task<CallToolResult> ListProjectsAsync(CancellationToken ct) =>
        AnswerAsync(async () => McpText.Projects(await projects.ListAsync(ct)));

    [McpServerTool(Name = "describe_project", Title = "Describe a project", ReadOnly = true, OpenWorld = false)]
    [Description("Describes how a project is organised: its item types with their fields and statuses, its link types, and its paths " +
                 "with the number of items in each. Shows what search_items can filter by.")]
    public Task<CallToolResult> DescribeProjectAsync([Description(ProjectKey)] string project, CancellationToken ct)
    {
        return AnswerAsync(async () =>
        {
            var summary = ValueOf(await projects.GetAsync(project, ct));
            var workflow = ValueOf(await projects.GetWorkflowAsync(project, ct));
            var all = ValueOf(await items.ListAsync(project, ItemSearch.All, ct));
            return McpText.Project(summary, workflow.Definition, all);
        });
    }

    [McpServerTool(Name = "search_items", Title = "Search items", ReadOnly = true, OpenWorld = false)]
    [Description("Searches requirements, acceptance criteria, tests, decisions and documents of a project. All conditions must hold; " +
                 "without any it lists every item. Gives title, type, status, path and id, at most 50. Read one in full with get_item.")]
    public Task<CallToolResult> SearchItemsAsync(
        [Description(ProjectKey)] string project,
        [Description("Words that must all occur in the item's title or texts, in any order, e.g. 'delete project'. " +
                     "Parts of words match too. Few words find more.")] string? text = null,
        [Description("An item type by name or prefix, e.g. requirement or REQ.")] string? type = null,
        [Description("Only items at this path or below it, e.g. ~/functional/projects.")] string? path = null,
        [Description("Only items with this status, e.g. approved.")] string? status = null,
        CancellationToken ct = default)
    {
        return AnswerAsync(async () =>
        {
            var under = string.IsNullOrWhiteSpace(path) ? null : ValueOf(ItemPath.Parse(path, "path"));
            var search = new ItemSearch(NullIfBlank(type), null, under, [], NullIfBlank(text), NullIfBlank(status));
            return McpText.Found(ValueOf(await items.ListAsync(project, search, ct)), search.Text);
        });
    }

    [McpServerTool(Name = "get_item", Title = "Read an item", ReadOnly = true, OpenWorld = false)]
    [Description("Reads one item in full: all its fields, its status and version, and its links. Items that cannot exist without it come in " +
                 "full too, so a requirement comes with its acceptance criteria. Can also read an older version, to see what has changed.")]
    public Task<CallToolResult> GetItemAsync(
        [Description(ProjectKey)] string project,
        [Description("The item's id, a UUID as search_items gives it.")] string id,
        [Description("An older version, e.g. 1. Leave out for the current one.")] int? version = null,
        CancellationToken ct = default)
    {
        return AnswerAsync(async () =>
        {
            if (!Guid.TryParse(id, out var itemId))
            {
                throw new RefusedException($"'{id}' is not an item id. Ids are UUIDs; find the item with search_items.");
            }

            var item = ValueOf(await items.GetAsync(project, itemId, ct));
            var older = version is { } number && number != item.Version ? ValueOf(await items.GetVersionAsync(project, itemId, number, ct)) : null;
            var workflow = ValueOf(await projects.GetWorkflowAsync(project, ct));
            var itemLinks = ValueOf(await links.ListAsync(project, itemId, type: null, suspect: null, ct));
            var linked = await ItemsOfAsync(project, itemLinks, ct);
            return McpText.Item(item, older, workflow.Definition, itemLinks, linked);
        });
    }

    [McpServerTool(Name = "list_suspect_links", Title = "List suspect links", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the links of a project that are in doubt: the item they point to has changed since the link was last reviewed, " +
                 "so the item they start from, e.g. an acceptance criterion or a test, may be out of date. " +
                 "Gives the version last reviewed and the current one; compare them with get_item.")]
    public Task<CallToolResult> ListSuspectLinksAsync([Description(ProjectKey)] string project, CancellationToken ct)
    {
        return AnswerAsync(async () =>
        {
            var suspect = ValueOf(await links.ListAsync(project, item: null, type: null, suspect: true, ct));
            var listed = suspect.Take(MaxListed).ToList();
            return McpText.SuspectLinks(suspect.Count, listed, await ItemsOfAsync(project, listed, ct));
        });
    }

    /// <summary>The items at both ends of the links, read with one call.</summary>
    private async Task<IReadOnlyDictionary<Guid, StoredItem>> ItemsOfAsync(string project, IReadOnlyList<Link> of, CancellationToken ct)
    {
        if (of.Count == 0)
        {
            return new Dictionary<Guid, StoredItem>();
        }

        var ids = of.SelectMany(l => new[] { l.From.Id, l.To.Id }).Distinct().ToList();
        return ValueOf(await items.ListAsync(project, ItemSearch.All with { Ids = ids }, ct)).ToDictionary(i => i.Id);
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>The value, or the end of the call with what went wrong as its answer.</summary>
    private static T ValueOf<T>(Result<T> result) =>
        result.IsSuccess ? result.Value! : throw new RefusedException(McpText.Failure(result.Error!));

    private static async Task<CallToolResult> AnswerAsync(Func<Task<string>> write)
    {
        try
        {
            return Answer(await write(), isError: false);
        }
        catch (RefusedException refused)
        {
            return Answer(refused.Message, isError: true);
        }
    }

    private static CallToolResult Answer(string text, bool isError) => new() { Content = [new TextContentBlock { Text = text }], IsError = isError };

    /// <summary>Ends a call the agent got wrong; never leaves this class.</summary>
    private sealed class RefusedException(string message) : Exception(message);
}
