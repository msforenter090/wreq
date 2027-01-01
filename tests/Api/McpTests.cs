using System.Net;
using System.Text;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using NSubstitute;
using NSubstitute.ClearExtensions;
using NSubstitute.ExceptionExtensions;
using Wreq.Core;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Api.Tests;

/// <summary>Everything goes through a real client, as an agent would do it.</summary>
public sealed class McpTests : IClassFixture<ApiHost>, IAsyncLifetime
{
    private static readonly DateTime _now = new(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc);
    private static readonly UserRef _ana = new(Guid.NewGuid(), "Ana");

    private static readonly ItemType _requirement = new(
        "requirement",
        ItemKind.Item,
        "REQ",
        [
            new Field("title", FieldType.String, IsRequired: true, [], null, null),
            new Field("priority", FieldType.Enum, IsRequired: true, ["must", "could"], null, null),
            new Field("estimate", FieldType.Integer, IsRequired: false, [], 0, 100),
            new Field("text", FieldType.Markdown, IsRequired: false, [], null, null),
        ]);

    private static readonly ItemType _criterion = new(
        "acceptanceCriterion",
        ItemKind.Item,
        "AC",
        [
            new Field("title", FieldType.String, IsRequired: true, [], null, null),
            new Field("then", FieldType.Markdown, IsRequired: true, [], null, null),
        ]);

    private static readonly LinkType _verifies = new(
        "verifies", "acceptanceCriterion", "requirement", SuspectOnChange: true, IsRequired: true);

    private static readonly LinkType _derivesFrom = new(
        "derivesFrom", "requirement", "requirement", SuspectOnChange: false, IsRequired: false);

    private readonly ApiHost _api;
    private McpClient _agent = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public McpTests(ApiHost api)
    {
        // The tests share the server, but not what one of them has told the services to answer.
        _api = api;
        _api.Projects.ClearSubstitute();
        _api.Items.ClearSubstitute();
        _api.Reader.ClearSubstitute();
        _api.Links.ClearSubstitute();
    }

    public async ValueTask InitializeAsync() => _agent = await McpClient.CreateAsync(
        new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri("http://localhost/mcp"), TransportMode = HttpTransportMode.StreamableHttp },
            _api.Client("agent")),
        cancellationToken: Ct);

    // AC-87
    [Fact]
    public async Task Every_tool_is_marked_as_one_that_only_reads()
    {
        var tools = await _agent.ListToolsAsync(cancellationToken: Ct);

        Assert.Equal(
            ["describe_project", "get_item", "list_projects", "list_suspect_links", "search_items"], tools.Select(t => t.Name).Order());
        Assert.All(tools, tool => Assert.Equal(
            (true, false), (tool.ProtocolTool.Annotations?.ReadOnlyHint, tool.ProtocolTool.Annotations?.DestructiveHint)));
        Assert.All(tools, tool => Assert.All(
            tool.JsonSchema.GetProperty("properties").EnumerateObject(),
            property => Assert.True(property.Value.TryGetProperty("description", out _), $"{tool.Name}: {property.Name}")));
    }

    [Fact]
    public void An_agent_is_told_how_to_begin() => Assert.Contains("search_items", _agent.ServerInstructions);

    // Clients that do not know the newest protocol begin in another way.
    [Fact]
    public async Task An_older_client_can_connect_too()
    {
        var answer = await PostAsync(
            """
            { "jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {
                "protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": { "name": "old", "version": "1" } } }
            """);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.False(answer.Headers.Contains("Mcp-Session-Id"));
        Assert.True(answer.Headers.CacheControl!.NoStore);
        var text = await answer.Content.ReadAsStringAsync(Ct);
        Assert.Contains("\"protocolVersion\":\"2025-06-18\"", text);
        Assert.Contains("search_items", text);
    }

    // It is no part of the API that has a version.
    [Fact]
    public async Task The_description_of_the_API_leaves_it_out() => Assert.DoesNotContain(
        "/mcp", await _api.Client(token: null).GetStringAsync("/openapi/v1.json", Ct));

    [Fact]
    public async Task Projects_are_listed_with_their_key_and_workflow()
    {
        _api.Projects.ListAsync(Arg.Any<CancellationToken>()).Returns(
            [new Project(4711, "SHOP", "Web shop", new WorkflowVersion(4712, "wreq", 3, _now, _ana), _now, _ana)]);

        Assert.Equal("- SHOP: Web shop (workflow wreq, version 3)", await CallAsync("list_projects"));
        await _api.Projects.Received(1).ListAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task No_projects_are_said_in_words() => Assert.Equal("There are no projects yet.", await CallAsync("list_projects"));

    [Fact]
    public async Task A_project_is_described_with_what_can_be_searched_for()
    {
        var document = new ItemType("testPlan", ItemKind.Document, "TP", []);
        _api.Projects.GetWorkflowAsync("SHOP", Arg.Any<CancellationToken>()).Returns(new DefinedWorkflow(
            new WorkflowVersion(4712, "wreq", 3, _now, _ana),
            new WorkflowDefinition(
                "wreq",
                [new Core.Workflows.Role("author", ["edit"])],
                new Flow([new("draft", "in-review", ["author"]), new("draft", "obsolete", ["author"]), new("in-review", "approved", ["author"]), new("approved", "obsolete", ["author"])]),
                [_requirement, document],
                [_verifies, _derivesFrom])));
        _api.Reader.ListPathsAsync("SHOP", Arg.Any<CancellationToken>()).Returns(
            new List<PathCount> { new("~", 1), new("~/orders", 12) });

        Assert.Equal(
            """
            SHOP uses version 3 of the workflow wreq.

            Statuses, the same for all items, with what can follow:
            - draft, where every item starts: in-review, obsolete
            - in-review: approved
            - approved: obsolete
            - obsolete: nothing, this is the end

            Item types, with their prefix and fields:
            - requirement (REQ)
              - title (required): string
              - priority (required): one of must, could
              - estimate: integer from 0 to 100
              - text: markdown
            - testPlan (TP, a document)

            Link types:
            - verifies: from acceptanceCriterion to requirement. Every acceptanceCriterion has one. In doubt when the requirement gets a new version
            - derivesFrom: from requirement to requirement

            Paths, with the number of items at each. A search for a path also finds what is below it:
            - ~: 1
            - ~/orders: 12
            """,
            await CallAsync("describe_project", new { project = "SHOP" }));
        await _api.Projects.Received(1).GetWorkflowAsync("SHOP", Arg.Any<CancellationToken>());
        await _api.Reader.Received(1).ListPathsAsync("SHOP", Arg.Any<CancellationToken>());
    }

    // AC-81
    [Fact]
    public async Task A_search_gives_one_line_for_each_item()
    {
        var item = Requirement(7);
        Found(item);

        var text = await CallAsync(
            "search_items", new { project = "SHOP", text = "PROJECT delete", type = "REQ", path = "~/orders", status = "draft" });

        Assert.Equal($"1 item fits:\n- REQ-7 Title 7 (requirement, draft, ~/orders) id: {item.Item.PublicId}", text);
        await ReceivedSearchAsync(("q", "PROJECT delete"), ("type", "REQ"), ("path", "~/orders"), ("status", "draft"));
    }

    [Fact]
    public async Task What_is_left_out_or_empty_is_no_condition()
    {
        Found();

        Assert.StartsWith("No item fits.", await CallAsync("search_items", new { project = "SHOP", text = "", type = (string?)null }));
        await ReceivedSearchAsync();
    }

    // AC-83
    [Theory]
    [InlineData(50, "50 items fit:")]
    [InlineData(51, "51 items fit (50 requirement, 1 acceptanceCriterion). These are the first 50. Narrow the search with")]
    public async Task A_long_result_is_cut(int count, string expected)
    {
        Found([.. Enumerable.Range(1, 50).Select(Requirement), .. Enumerable.Range(1, count - 50).Select(Criterion)]);

        var lines = (await CallAsync("search_items", new { project = "SHOP" })).Split('\n');

        Assert.StartsWith(expected, lines[0]);
        Assert.Equal(50, lines.Count(line => line.StartsWith("- ")));
    }

    // AC-82, AC-117
    [Fact]
    public async Task An_item_comes_with_its_links_and_its_criteria()
    {
        var (item, criterion) = (Requirement(7), Criterion(5));
        var other = End(4720, "requirement", 3, "Orders", version: 1);
        _api.Reader.ReadAsync("SHOP", "REQ-7", null, Arg.Any<CancellationToken>()).Returns(new ItemInFull(
            item,
            null,
            [
                Link(_derivesFrom, EndOf(item), other, reviewed: 1),
                Link(_verifies, EndOf(criterion), EndOf(item), reviewed: 1),
                Link(_derivesFrom, other, EndOf(item), reviewed: 1),
            ],
            [criterion]));

        var text = await CallAsync("get_item", new { project = "SHOP", id = "REQ-7" });

        Assert.Equal(
            $"""
            REQ-7 Title 7
            (requirement, draft, ~/orders) id: {item.Item.PublicId}
            version 2, started on 2027-01-01 by Ana

            priority: must
            estimate: 5
            text:
              First line

              priority: not a field

            Links:
            - derivesFrom: REQ-3 Orders (requirement, approved) id: {other.PublicId}
            - derivesFrom this: REQ-3 Orders (requirement, approved) id: {other.PublicId}

            ---
            AC-5 Criterion 5
            (acceptanceCriterion, approved, ~/orders) id: {criterion.Item.PublicId}
            version 1, started on 2027-01-01 by Ana
            verifies REQ-7. In doubt: last reviewed with version 1 of REQ-7, which is now at version 2

            then:
              It works
            """,
            text);
        await _api.Reader.Received(1).ReadAsync("SHOP", "REQ-7", null, Arg.Any<CancellationToken>());
    }

    // AC-85
    [Theory]
    [InlineData(1)]
    [InlineData("1")]
    public async Task An_older_version_says_which_one_is_current(object version)
    {
        var (item, criterion) = (Requirement(7), Criterion(5));
        var older = new TypedVersion(
            new ItemVersion(1, "approved", _now.AddDays(-1), _ana),
            new Dictionary<string, FieldValue> { ["title"] = new TextValue("First title"), ["priority"] = new TextValue("could") },
            _requirement);
        _api.Reader.ReadAsync("SHOP", "REQ-7", 1, Arg.Any<CancellationToken>()).Returns(
            new ItemInFull(item, older, [Link(_verifies, EndOf(criterion), EndOf(item), reviewed: 2)], []));

        Assert.Equal(
            $"""
            This is version 1. The current one is version 2, draft.

            REQ-7 First title
            (requirement, approved, ~/orders) id: {item.Item.PublicId}
            version 1, started on 2026-12-31 by Ana

            priority: could

            Links, as they are now:
            - verifies this: AC-5 Criterion 5 (acceptanceCriterion, approved) id: {criterion.Item.PublicId}
            """,
            await CallAsync("get_item", new { project = "SHOP", id = "REQ-7", version }));
    }

    // AC-84
    [Fact]
    public async Task A_link_in_doubt_names_both_items_and_both_versions()
    {
        var (item, criterion) = (Requirement(7), Criterion(5));
        _api.Links.SearchAsync(default!, default!, default).ReturnsForAnyArgs(
            new List<TypedLink> { Link(_verifies, EndOf(criterion), EndOf(item), reviewed: 1) });

        Assert.StartsWith(
            $"""
            1 link is in doubt:
            - AC-5 Criterion 5 (acceptanceCriterion, approved) id: {criterion.Item.PublicId}
              verifies: REQ-7 Title 7 (requirement, draft) id: {item.Item.PublicId}
              last reviewed with version 1 of REQ-7, which is now at version 2

            """,
            await CallAsync("list_suspect_links", new { project = "SHOP" }));
        await _api.Links.Received(1).SearchAsync(
            "SHOP",
            Arg.Is<IReadOnlyList<KeyValuePair<string, string>>>(c => c.SequenceEqual(new[] { KeyValuePair.Create("suspect", "true") })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task No_doubt_is_said_in_words()
    {
        _api.Links.SearchAsync(default!, default!, default).ReturnsForAnyArgs(new List<TypedLink>());

        Assert.Equal("No link is in doubt.", await CallAsync("list_suspect_links", new { project = "SHOP" }));
    }

    // AC-86
    [Theory]
    [InlineData("item.notFound", "search_items finds items")]
    [InlineData("project.notFound", "list_projects gives the keys")]
    public async Task A_refusal_says_what_to_do(string code, string advice)
    {
        _api.Reader.ReadAsync(default!, default!, default, default).ReturnsForAnyArgs(
            new Error(ErrorKind.NotFound, code, "It is not there."));

        var text = await CallAsync("get_item", new { project = "SHOP", id = "REQ-42" }, isError: true);

        Assert.StartsWith($"It is not there.\n{advice}", text);
    }

    [Fact]
    public async Task Every_tool_passes_on_that_there_is_no_such_project()
    {
        var error = new Error(ErrorKind.NotFound, "project.notFound", "Not there.");
        _api.Projects.GetWorkflowAsync(default!, default).ReturnsForAnyArgs(error);
        _api.Items.SearchAsync(default!, default!, default).ReturnsForAnyArgs(error);
        _api.Links.SearchAsync(default!, default!, default).ReturnsForAnyArgs(error);

        foreach (var tool in new[] { "describe_project", "search_items", "list_suspect_links" })
        {
            Assert.StartsWith("Not there.", await CallAsync(tool, new { project = "NONE" }, isError: true));
        }

        await _api.Reader.DidNotReceiveWithAnyArgs().ListPathsAsync(default!, default);
    }

    [Fact]
    public async Task All_problems_of_a_search_are_named_as_the_tool_calls_them()
    {
        var problems = new Problems();
        problems.Add("q", "Too long.");
        problems.Add("status", "Unknown.");
        _api.Items.SearchAsync(default!, default!, default).ReturnsForAnyArgs(problems.ToError("items.invalidQuery", "Not valid."));

        Assert.StartsWith(
            "Not valid.\n- text: Too long.\n- status: Unknown.\ndescribe_project says",
            await CallAsync("search_items", new { project = "SHOP", text = "x" }, isError: true));
    }

    [Theory]
    [InlineData("get_item", """{ "project": "SHOP" }""", "- id: Required.")]
    [InlineData("get_item", """{ "project": "SHOP", "id": null }""", "- id: Required.")]
    [InlineData("get_item", """{ "project": "SHOP", "id": 7 }""", "- id: Has to be a text.")]
    [InlineData("get_item", """{ "project": "SHOP", "id": "REQ-7", "version": "first" }""", "- version: Has to be a whole number.")]
    [InlineData("get_item", """{ "project": "SHOP", "id": "REQ-7", "version": 1.5 }""", "- version: Has to be a whole number.")]
    [InlineData("get_item", """{ "project": "SHOP", "id": "REQ-7", "version": 99999999999 }""", "- version: Has to be a whole number.")]
    [InlineData("search_items", """{ "project": "SHOP", "kind": "document" }""", "- kind: Unknown. Possible: project, text, type, path, status.")]
    [InlineData("search_items", """{ "project": "SHOP", "type": ["REQ"] }""", "- type: Has to be a text.")]
    [InlineData("list_projects", """{ "project": "SHOP" }""", "- project: Unknown. This tool takes no arguments.")]
    public async Task Wrong_arguments_are_explained(string tool, string arguments, string expected)
    {
        Assert.Equal(
            $"{tool} was called in a wrong way.\n{expected}",
            await CallAsync(tool, JsonSerializer.Deserialize<JsonElement>(arguments), isError: true));
        Assert.Empty(_api.Items.ReceivedCalls());
        Assert.Empty(_api.Reader.ReceivedCalls());
        Assert.Empty(_api.Projects.ReceivedCalls());
    }

    [Fact]
    public async Task A_bug_is_answered_without_its_details()
    {
        _api.Projects.ListAsync(default).ThrowsAsyncForAnyArgs(new InvalidOperationException("The secret reason"));

        Assert.DoesNotContain("secret reason", await CallAsync("list_projects", isError: true));
    }

    // AC-88
    [Fact]
    public async Task Another_host_name_is_refused() =>
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync("{}", "wreq.example.org")).StatusCode);

    public ValueTask DisposeAsync() => _agent.DisposeAsync();

    private static TypedItem Requirement(int number) => Item(_requirement, number, 2, "draft", new()
    {
        ["title"] = new TextValue($"Title {number}"),
        ["priority"] = new TextValue("must"),
        ["estimate"] = new IntegerValue(5),
        ["text"] = new MarkdownValue("First line\n\npriority: not a field\n"),
    });

    private static TypedItem Criterion(int number) => Item(_criterion, number, 1, "approved", new()
    {
        ["title"] = new TextValue($"Criterion {number}"),
        ["then"] = new MarkdownValue("It works"),
    });

    private static TypedItem Item(ItemType type, int number, int version, string status, Dictionary<string, FieldValue> fields) => new(
        new Item(
            type == _requirement ? 471100 + number : 471200 + number,
            Guid.NewGuid(),
            type.Name,
            number,
            "~/orders",
            9,
            new ItemVersion(version, status, _now, _ana),
            fields,
            _now,
            _ana,
            _now,
            _ana),
        type);

    private static LinkEnd EndOf(TypedItem item) => new(
        item.Item.Id,
        item.Item.PublicId,
        item.Item.Type,
        item.Item.Number,
        item.Item.Title,
        item.Item.Version.Version,
        item.Item.Version.Status,
        item.Item.Revision);

    private static LinkEnd End(int id, string type, int number, string title, int version) =>
        new(id, Guid.NewGuid(), type, number, title, version, "approved", 1);

    private static TypedLink Link(LinkType type, LinkEnd from, LinkEnd to, int reviewed) => new(
        new Link(4715, Guid.NewGuid(), type.Name, from, to, reviewed, _now, _ana, null, null),
        type,
        type == _verifies ? _criterion : _requirement,
        _requirement);

    private void Found(params TypedItem[] items) =>
        _api.Items.SearchAsync(default!, default!, default).ReturnsForAnyArgs(items.ToList());

    private Task ReceivedSearchAsync(params (string Name, string Value)[] conditions) => _api.Items.Received(1).SearchAsync(
        "SHOP",
        Arg.Is<IReadOnlyList<KeyValuePair<string, string>>>(c => c.Select(p => ValueTuple.Create(p.Key, p.Value)).SequenceEqual(conditions)),
        Arg.Any<CancellationToken>());

    /// <param name="arguments">An object with the arguments, or nothing.</param>
    private async Task<string> CallAsync(string tool, object? arguments = null, bool isError = false)
    {
        var given = JsonSerializer.SerializeToElement(arguments ?? new { }).EnumerateObject()
            .ToDictionary(argument => argument.Name, argument => (object?)argument.Value);
        var answer = await _agent.CallToolAsync(tool, given, cancellationToken: Ct);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(answer.Content)).Text;
        Assert.True(isError == (answer.IsError ?? false), text);
        return text;
    }

    private Task<HttpResponseMessage> PostAsync(string body, string host = "localhost")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Headers = { Host = host, Accept = { new("application/json"), new("text/event-stream") } },
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        return _api.Client("agent").SendAsync(request, Ct);
    }
}
