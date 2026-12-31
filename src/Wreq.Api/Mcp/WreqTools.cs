using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;

namespace Wreq.Api.Mcp;

/// <summary>
/// What an agent can do. The descriptions are written for the agent, which decides by them what to call.
/// </summary>
public sealed class WreqTools(IProjectService projects, IItemService items, IItemReader reader, ILinkService links)
{
    private const int MaxFound = 50;
    private const string KeyOfProject = "The key of the project, such as SHOP. list_projects gives the keys.";

    [McpServerTool(Name = "list_projects", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("Lists all projects with their key, name and workflow. Every other tool needs the key.")]
    public async Task<CallToolResult> ListProjectsAsync(CancellationToken ct) =>
        ToolAnswer.Of(ToolText.OfProjects(await projects.ListAsync(ct)));

    [McpServerTool(Name = "describe_project", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Says how a project is organised: its item types with their fields and statuses, its link types, and its paths with their "
        + "number of items. Use it to find out what search_items can look for.")]
    public async Task<CallToolResult> DescribeProjectAsync([Description(KeyOfProject)] string project, CancellationToken ct)
    {
        var workflow = await projects.GetWorkflowAsync(project, ct);
        if (!workflow.IsSuccess)
        {
            return ToolAnswer.Refuse(workflow.Error);
        }

        var paths = await reader.ListPathsAsync(project, ct);
        return paths.IsSuccess
            ? ToolAnswer.Of(ToolText.OfWorkflow(project, workflow.Value, paths.Value))
            : ToolAnswer.Refuse(paths.Error);
    }

    [McpServerTool(Name = "search_items", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Finds items by words, type, path and status. All that is given has to fit. Gives one line for each item, with its number, "
        + "title, type, status, path and id, and at most 50 of them. Read an item in full with get_item.")]
    public async Task<CallToolResult> SearchItemsAsync(
        [Description(KeyOfProject)] string project,
        [Description(
            "Words that all have to be in the title or a long text of the item, in any order and in upper or lower case. Parts of "
            + "words count too. The number of an item, such as REQ-42, finds that item.")]
        string? text = null,
        [Description("An item type by its name or prefix, such as requirement or REQ. describe_project gives them.")]
        string? type = null,
        [Description("Items at this path and below it, such as ~/functional. describe_project gives the paths.")]
        string? path = null,
        [Description("A status, such as approved. describe_project gives those of each type.")]
        string? status = null,
        CancellationToken ct = default)
    {
        var conditions = new[] { ("q", text), ("type", type), ("path", path), ("status", status) }
            .Where(condition => !string.IsNullOrWhiteSpace(condition.Item2))
            .Select(condition => KeyValuePair.Create(condition.Item1, condition.Item2!))
            .ToList();
        var found = await items.SearchAsync(project, conditions, ct);
        return found.IsSuccess
            ? ToolAnswer.Of(ToolText.OfFound(found.Value, MaxFound))
            : ToolAnswer.Refuse(found.Error);
    }

    [McpServerTool(Name = "get_item", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Reads one item in full: its fields, status, version and links. Items that cannot exist without it come in full too, so a "
        + "requirement comes with its acceptance criteria. Can also read an older version, to see what has changed.")]
    public async Task<CallToolResult> GetItemAsync(
        [Description(KeyOfProject)] string project,
        [Description("The number of the item, such as REQ-42, or its id.")] string id,
        [Description("An older version, such as 1. Leave it out for the current one.")] int? version = null,
        CancellationToken ct = default)
    {
        var read = await reader.ReadAsync(project, id, version, ct);
        return read.IsSuccess ? ToolAnswer.Of(ToolText.OfItem(read.Value)) : ToolAnswer.Refuse(read.Error);
    }

    [McpServerTool(Name = "list_suspect_links", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Lists the links that a change has put in doubt: the item at one end may not fit the other one any more, because that has a "
        + "new version since somebody last reviewed the link. Gives both versions of each.")]
    public async Task<CallToolResult> ListSuspectLinksAsync([Description(KeyOfProject)] string project, CancellationToken ct)
    {
        var found = await links.SearchAsync(project, [KeyValuePair.Create("suspect", "true")], ct);
        return found.IsSuccess ? ToolAnswer.Of(ToolText.OfSuspectLinks(found.Value)) : ToolAnswer.Refuse(found.Error);
    }
}
