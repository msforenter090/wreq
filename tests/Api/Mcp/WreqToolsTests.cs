using System.Net;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Wreq.Api.Mcp;
using Wreq.Core.Common;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;
using static Wreq.Api.Tests.TestData;

namespace Wreq.Api.Tests.Mcp;

/// <summary>Calls the MCP server as an agent does, with a real MCP client; the services are mocks.</summary>
public sealed class WreqToolsTests : IAsyncLifetime
{
    private static readonly StoredItem Requirement = Item("requirement", "Delete a project", ("kind", FieldValue.Text("functional")),
        ("estimate", FieldValue.Integer(3)), ("text", FieldValue.Markdown("Everything goes.\n\n## Except\n\nThe workflow.")));

    private static readonly StoredItem Criterion = Item("acceptanceCriterion", "Items are gone", ("then", FieldValue.Markdown("No items are left")));

    private static readonly StoredItem Parent = Item("requirement", "Projects");

    private readonly ApiFactory _api = new();
    private McpClient _mcp = null!;

    public async Task InitializeAsync()
    {
        _mcp = await McpClient.CreateAsync(new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri(_api.Client.BaseAddress!, "/mcp") }, _api.Client));
        _api.Projects.GetAsync("WREQ", Arg.Any<CancellationToken>()).Returns(new ProjectSummary("WREQ", "wreq", "default", 1, Now));
        _api.Projects.GetWorkflowAsync("WREQ", Arg.Any<CancellationToken>()).Returns(Details() with { Definition = Workflow });
        _api.Items.GetAsync("WREQ", Requirement.Id, Arg.Any<CancellationToken>()).Returns(Requirement);
        _api.Links.ListAsync("WREQ", Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<bool?>(), Arg.Any<CancellationToken>()).Returns(new List<Link>());
        ReturnItems(Requirement, Criterion, Parent);
    }

    public async Task DisposeAsync()
    {
        await _mcp.DisposeAsync();
        _api.Dispose();
    }

    private static WorkflowDefinition Workflow => new(
        2,
        "default",
        [
            new("requirement", "REQ", ItemKind.Item,
                [
                    new("title", FieldType.String, true, []), new("text", FieldType.Markdown, true, []),
                    new("kind", FieldType.Enum, true, ["functional", "constraint"]), new("estimate", FieldType.Integer, false, []),
                ],
                ["draft", "approved"], "draft"),
            new("acceptanceCriterion", "AC", ItemKind.Item,
                [new("title", FieldType.String, true, []), new("then", FieldType.Markdown, true, [])], ["draft"], "draft"),
            new("testPlan", "TP", ItemKind.Document, [new("title", FieldType.String, true, [])], ["draft"], "draft"),
        ],
        [new("verifies", "acceptanceCriterion", "requirement", true, Required: true), new("derivesFrom", "requirement", "requirement", true)]);

    private static StoredItem Item(string type, string title, params (string Name, FieldValue Value)[] fields) => new(
        Guid.NewGuid(), "WREQ", type, ItemPath.Parse("~/functional").Value!, 1, 1, "draft",
        fields.Append(("title", FieldValue.Text(title))).ToDictionary(f => f.Item1, f => f.Item2),
        Now, SystemUser.Name, Now, SystemUser.Name);

    private static Link LinkOf(string type, StoredItem from, StoredItem to, int reviewed = 1) => new(
        Guid.NewGuid(), type, new LinkedItem(from.Id, from.Type, from.Version), new LinkedItem(to.Id, to.Type, to.Version),
        reviewed < to.Version, reviewed, Now, SystemUser.Name);

    private void ReturnItems(params StoredItem[] items) =>
        _api.Items.ListAsync("WREQ", Arg.Any<ItemSearch>(), Arg.Any<CancellationToken>()).Returns(items);

    private void ReturnLinks(params Link[] links) =>
        _api.Links.ListAsync("WREQ", Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<bool?>(), Arg.Any<CancellationToken>()).Returns(links);

    private async Task<string> CallAsync(string tool, bool fails = false, params (string Name, object? Value)[] arguments)
    {
        var result = await _mcp.CallToolAsync(tool, arguments.ToDictionary(a => a.Name, a => a.Value));
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.True(fails == (result.IsError ?? false), text);
        return text;
    }

    // AC-87
    [Fact]
    public async Task Every_tool_says_that_it_only_reads()
    {
        var tools = await _mcp.ListToolsAsync();

        Assert.Equal(
            ["describe_project", "get_item", "list_projects", "list_suspect_links", "search_items"],
            tools.Select(t => t.Name).Order(StringComparer.Ordinal));
        Assert.All(tools, t => Assert.True(t.ProtocolTool.Annotations?.ReadOnlyHint));
        Assert.All(tools, t => Assert.NotEqual(true, t.ProtocolTool.Annotations?.DestructiveHint));
    }

    [Fact]
    public async Task Instructions_and_descriptions_are_short_enough_that_claude_code_does_not_cut_them()
    {
        Assert.InRange(_mcp.ServerInstructions!.Length, 1, 4096);
        Assert.All(await _mcp.ListToolsAsync(), t => Assert.InRange(t.Description.Length, 1, 4096));
    }

    [Fact]
    public async Task List_projects_gives_the_keys()
    {
        _api.Projects.ListAsync(Arg.Any<CancellationToken>()).Returns([new ProjectSummary("WREQ", "wreq", "default", 1, Now)]);

        Assert.Equal("- WREQ: wreq (workflow default, version 1)", await CallAsync("list_projects"));

        await _api.Projects.Received(1).ListAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Describe_project_shows_types_link_types_and_paths_with_counts()
    {
        var text = await CallAsync("describe_project", arguments: ("project", "WREQ"));

        Assert.Contains("- requirement (REQ), 2 items\n  - fields: title (string, required); text (markdown, required); " +
            "kind (functional | constraint, required); estimate (integer)\n  - statuses: draft, approved; new items are draft", text, StringComparison.Ordinal);
        Assert.Contains("- testPlan (TP, document), 0 items", text, StringComparison.Ordinal);
        Assert.Contains("- verifies: acceptanceCriterion -> requirement; every acceptanceCriterion has at least one; suspect after the requirement changes",
            text, StringComparison.Ordinal);
        Assert.Contains("- ~/functional: 3", text, StringComparison.Ordinal);
        await _api.Items.Received(1).ListAsync("WREQ", ItemSearch.All, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Search_passes_every_condition_to_the_service_once()
    {
        await CallAsync("search_items", arguments:
            [("project", "WREQ"), ("text", " delete project "), ("type", "REQ"), ("path", "~/functional/"), ("status", "draft")]);

        await _api.Items.Received(1).ListAsync(
            "WREQ",
            Arg.Is<ItemSearch>(s => s.Text == "delete project" && s.Type == "REQ" && s.Path!.Value == "/functional" && s.Status == "draft" &&
                s.Kind == null && s.Ids == null && s.Fields.Count == 0),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Search_ignores_blank_conditions()
    {
        await CallAsync("search_items", arguments: [("project", "WREQ"), ("text", ""), ("type", " "), ("path", ""), ("status", null)]);

        await _api.Items.Received(1).ListAsync(
            "WREQ",
            Arg.Is<ItemSearch>(s => s.Text == null && s.Type == null && s.Path == null && s.Status == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Search_gives_one_line_per_item_without_its_texts_and_matches_in_the_title_first()
    {
        ReturnItems(Parent, Requirement);

        var text = await CallAsync("search_items", arguments: [("project", "WREQ"), ("text", "PROJECT delete")]);

        Assert.Equal(
            $"2 items found.\n\n- Delete a project (requirement, draft, ~/functional) id: {Requirement.Id}\n" +
            $"- Projects (requirement, draft, ~/functional) id: {Parent.Id}", text);
    }

    // AC-83
    [Theory]
    [InlineData(WreqTools.MaxListed, "50 items found.")]
    [InlineData(WreqTools.MaxListed + 1, "51 items found, the first 50 are listed. Add a condition to narrow the search.")]
    public async Task Search_lists_at_most_50_items_and_says_how_many_there_are(int found, string expected)
    {
        ReturnItems([.. Enumerable.Range(1, found).Select(n => Item("requirement", $"Number {n}"))]);

        var lines = (await CallAsync("search_items", arguments: ("project", "WREQ"))).Split('\n');

        Assert.Equal(expected, lines[0]);
        Assert.Equal(WreqTools.MaxListed, lines.Count(l => l.StartsWith("- ", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Search_with_an_invalid_path_says_so_without_calling_the_service()
    {
        var text = await CallAsync("search_items", fails: true, ("project", "WREQ"), ("path", "functional"));

        Assert.Contains("- path: ", text, StringComparison.Ordinal);
        Assert.Empty(_api.Items.ReceivedCalls());
    }

    [Fact]
    public async Task A_refused_search_names_every_problem_and_where_to_look()
    {
        _api.Items.ListAsync("WREQ", Arg.Any<ItemSearch>(), Arg.Any<CancellationToken>()).Returns(
            Error.Validation("items.invalidQuery", "The search is not valid.", [new("type", "Unknown item type or prefix 'XX'."), new("status", "None has it.")]));

        var text = await CallAsync("search_items", fails: true, ("project", "WREQ"), ("type", "XX"), ("status", "done"));

        Assert.Equal("The search is not valid. describe_project shows the types, statuses and paths.\n" +
            "- type: Unknown item type or prefix 'XX'.\n- status: None has it.", text);
    }

    // AC-82
    [Fact]
    public async Task Get_item_gives_the_fields_the_criteria_in_full_and_the_other_links()
    {
        ReturnLinks(LinkOf("verifies", Criterion, Requirement), LinkOf("derivesFrom", Requirement, Parent), LinkOf("derivesFrom", Parent, Requirement));

        var text = await CallAsync("get_item", arguments: [("project", "WREQ"), ("id", Requirement.Id)]);

        Assert.Equal($"""
            # Delete a project

            - id: {Requirement.Id}
            - type: requirement
            - status: draft
            - version: 1
            - path: ~/functional
            - last changed: 2026-12-27 10:00 UTC
            - kind: functional
            - estimate: 3

            <text>
            Everything goes.

            ## Except

            The workflow.
            </text>

            ## 1 item of type acceptanceCriterion (link verifies)

            ### Items are gone

            - id: {Criterion.Id}
            - status: draft

            <then>
            No items are left
            </then>

            ## Other links

            - this derivesFrom "Projects" (requirement, draft, id: {Parent.Id})
            - "Projects" (requirement, draft, id: {Parent.Id}) derivesFrom this
            """, text);
        await _api.Links.Received(1).ListAsync("WREQ", Requirement.Id, null, null, Arg.Any<CancellationToken>());
        await _api.Items.Received(1).ListAsync(
            "WREQ",
            Arg.Is<ItemSearch>(s => s.Ids!.Order().SequenceEqual(new[] { Requirement.Id, Criterion.Id, Parent.Id }.Order())),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_item_without_links_does_not_look_for_linked_items()
    {
        var text = await CallAsync("get_item", arguments: [("project", "WREQ"), ("id", Requirement.Id)]);

        Assert.EndsWith("</text>", text, StringComparison.Ordinal);
        await _api.Items.DidNotReceive().ListAsync(Arg.Any<string>(), Arg.Any<ItemSearch>(), Arg.Any<CancellationToken>());
        await _api.Items.DidNotReceive().GetVersionAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_item_marks_criteria_and_links_that_are_suspect()
    {
        var changed = Requirement with { Version = 3 };
        _api.Items.GetAsync("WREQ", Requirement.Id, Arg.Any<CancellationToken>()).Returns(changed);
        ReturnItems(changed, Criterion, Parent);
        ReturnLinks(LinkOf("verifies", Criterion, changed), LinkOf("derivesFrom", Parent, changed, reviewed: 2));

        var text = await CallAsync("get_item", arguments: [("project", "WREQ"), ("id", Requirement.Id)]);

        Assert.Contains("- version: 3, the current one; older ones can be read too", text, StringComparison.Ordinal);
        Assert.Contains("- status: draft\n- suspect: last reviewed against version 1, now version 3\n", text, StringComparison.Ordinal);
        Assert.Contains("derivesFrom this; suspect: last reviewed against version 2, now version 3", text, StringComparison.Ordinal);
    }

    // AC-85
    [Fact]
    public async Task Get_item_reads_an_older_version_and_says_which_one_is_current()
    {
        _api.Items.GetAsync("WREQ", Requirement.Id, Arg.Any<CancellationToken>()).Returns(Requirement with { Version = 2 });
        _api.Items.GetVersionAsync("WREQ", Requirement.Id, 1, Arg.Any<CancellationToken>()).Returns(new ItemVersionDetails(
            1, "approved", new Dictionary<string, FieldValue> { ["title"] = FieldValue.Text("Old title") }, Now, SystemUser.Name));

        var text = await CallAsync("get_item", arguments: [("project", "WREQ"), ("id", Requirement.Id), ("version", 1)]);

        Assert.StartsWith("# Old title\n", text, StringComparison.Ordinal);
        Assert.Contains("- status: approved\n- version: 1, an older one; the current version is 2\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Everything goes.", text, StringComparison.Ordinal);
    }

    // AC-86
    [Fact]
    public async Task Get_item_with_something_else_than_a_uuid_says_how_to_find_the_item()
    {
        var text = await CallAsync("get_item", fails: true, ("project", "WREQ"), ("id", "REQ-42"));

        Assert.Equal("'REQ-42' is not an item id. Ids are UUIDs; find the item with search_items.", text);
        Assert.Empty(_api.Items.ReceivedCalls());
    }

    [Fact]
    public async Task Suspect_links_name_both_items_and_versions()
    {
        var changed = Requirement with { Version = 2 };
        ReturnItems(changed, Criterion);
        ReturnLinks(LinkOf("verifies", Criterion, changed));

        var text = await CallAsync("list_suspect_links", arguments: ("project", "WREQ"));

        Assert.Equal($"1 suspect link.\n\n- \"Items are gone\" (acceptanceCriterion, draft, id: {Criterion.Id}) verifies " +
            $"\"Delete a project\" (requirement, draft, id: {Requirement.Id}): last reviewed against version 1, now version 2", text);
        await _api.Links.Received(1).ListAsync("WREQ", null, null, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Answers_do_not_say_who_changed_an_item()
    {
        ReturnLinks(LinkOf("verifies", Criterion, Requirement), LinkOf("derivesFrom", Requirement, Parent));

        (string, object?) project = ("project", "WREQ");
        string[] answers =
        [
            await CallAsync("describe_project", arguments: project), await CallAsync("search_items", arguments: project),
            await CallAsync("get_item", arguments: [project, ("id", Requirement.Id)]), await CallAsync("list_suspect_links", arguments: project),
        ];

        Assert.All(answers, a => Assert.DoesNotContain(SystemUser.Name, a, StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_unknown_project_is_an_answer_the_agent_can_act_on()
    {
        _api.Projects.GetAsync("NONE", Arg.Any<CancellationToken>()).Returns(Error.NotFound("project.notFound", "Project 'NONE' does not exist."));

        Assert.Equal("Project 'NONE' does not exist. list_projects gives the keys.",
            await CallAsync("describe_project", fails: true, ("project", "NONE")));
    }

    [Fact]
    public async Task An_unexpected_error_does_not_show_its_message()
    {
        _api.Projects.ListAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("secret path"));

        Assert.DoesNotContain("secret", await CallAsync("list_projects", fails: true), StringComparison.Ordinal);
    }

    // AC-88
    [Theory]
    [InlineData("localhost:5080", HttpStatusCode.OK)]
    [InlineData("127.0.0.1:5080", HttpStatusCode.OK)]
    [InlineData("evil.example", HttpStatusCode.BadRequest)]
    public async Task Only_local_host_names_are_answered(string host, HttpStatusCode expected)
    {
        _api.Projects.ListAsync(Arg.Any<CancellationToken>()).Returns([]);
        using var request = new HttpRequestMessage(HttpMethod.Get, Url("/projects"));
        request.Headers.Host = host;

        Assert.Equal(expected, (await _api.Client.SendAsync(request)).StatusCode);
    }
}
