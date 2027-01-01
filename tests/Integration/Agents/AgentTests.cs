using System.Net;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Wreq.Integration.Tests.Agents;

/// <summary>An agent with a token of its own, which reads what Ana writes.</summary>
public sealed class AgentTests : IAsyncLifetime
{
    private const string Workflow = """
        schemaVersion: 3
        name: agents
        roles: { author: { can: [create, edit, link, review-links, remove] } }
        flow:
          draft: { in-review: [author], approved: [author], obsolete: [author] }
          in-review: { draft: [author] }
          approved: { draft: [author], obsolete: [author] }
        itemTypes:
          requirement:
            prefix: REQ
            fields:
              title: { type: string, required: true }
              text: { type: markdown }
              estimate: { type: integer }
          acceptanceCriterion:
            prefix: AC
            fields:
              title: { type: string, required: true }
              then: { type: markdown, required: true }
        linkTypes:
          verifies: { from: acceptanceCriterion, to: requirement, suspectOnChange: true, required: true }
          derivesFrom: { from: requirement, to: requirement, suspectOnChange: true }
        """;

    private const string Items = "/v1/projects/SHOP/items";

    private readonly Database _database = new();
    private readonly WreqServer _server;
    private ApiUser _ana = null!;
    private McpClient _agent = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public AgentTests() => _server = new WreqServer(_database);

    public async ValueTask InitializeAsync()
    {
        _ana = await ApiUser.SignInAsync(_server, _database, "Ana");
        await _ana.UploadWorkflowAsync(Workflow);
        await _ana.PostAsync("/v1/projects", new { key = "SHOP", name = "Web shop", workflow = new { name = "agents" } });
        _agent = await ConnectAsync(await _server.CreateAgentTokenAsync(await _server.SignInAsync("Ana@example.org")));
    }

    // AC-81
    [Fact]
    public async Task An_agent_finds_a_requirement_by_words()
    {
        var wanted = await RequirementAsync("Delete a project", path: "~/projects");
        await RequirementAsync("Delete an item");

        Assert.Equal(
            $"1 item fits:\n- REQ-1 Delete a project (requirement, draft, ~/projects) id: {Id(wanted)}",
            await CallAsync("search_items", new { project = "SHOP", text = "PROJECT delete" }));
        Assert.StartsWith("1 item fits", await CallAsync("search_items", new { project = "SHOP", type = "REQ", path = "~/projects", status = "draft" }));
        Assert.StartsWith("1 item fits:\n- REQ-2 ", await CallAsync("search_items", new { project = "SHOP", text = "req-2" }));
    }

    // AC-82, AC-117
    [Fact]
    public async Task An_agent_reads_a_requirement_with_its_criteria()
    {
        var other = await RequirementAsync("Manage projects");
        var requirement = await RequirementAsync("Delete a project", text: "With everything in it.", estimate: 5);
        var criterion = await CriterionAsync("Project deleted", requirement, then: "It is gone");
        await CriterionAsync("Something else", other, then: "Not wanted here");
        await _ana.PostAsync("/v1/projects/SHOP/links", new { type = "derivesFrom", from = Id(requirement), to = Id(other) });

        var text = await CallAsync("get_item", new { project = "SHOP", id = "REQ-2" });

        Assert.Equal(
            $"""
            REQ-2 Delete a project
            (requirement, draft, ~) id: {Id(requirement)}
            version 1, started on 2027-01-01 by Ana

            text:
              With everything in it.
            estimate: 5

            Links:
            - derivesFrom: REQ-1 Manage projects (requirement, draft) id: {Id(other)}

            ---
            AC-1 Project deleted
            (acceptanceCriterion, draft, ~) id: {Id(criterion)}
            version 1, started on 2027-01-01 by Ana
            verifies REQ-2

            then:
              It is gone
            """,
            text);
        Assert.Equal(text, await CallAsync("get_item", new { project = "SHOP", id = Id(requirement) }));
        Assert.DoesNotContain("@example.org", text);
    }

    // AC-83
    [Fact]
    public async Task A_long_result_is_cut()
    {
        for (var i = 1; i <= 51; i++)
        {
            await RequirementAsync($"Requirement {i}");
        }

        var lines = (await CallAsync("search_items", new { project = "SHOP", text = "requirement" })).Split('\n');

        Assert.StartsWith("51 items fit", lines[0]);
        Assert.Contains("Narrow the search", lines[0]);
        Assert.Equal(50, lines.Count(line => line.StartsWith("- REQ-")));
    }

    // AC-84, AC-85
    [Fact]
    public async Task An_agent_sees_what_a_change_puts_in_doubt_and_what_has_changed()
    {
        var requirement = await RequirementAsync("Delete a project", text: "First words.");
        var criterion = await CriterionAsync("Project deleted", requirement);
        requirement = await SetStatusAsync("approved");
        Assert.Equal("No link is in doubt.", await CallAsync("list_suspect_links", new { project = "SHOP" }));

        requirement = await SetStatusAsync("draft");
        requirement = await _ana.PutAsync(
            $"{Items}/{Id(requirement)}",
            new { revision = Revision(requirement), fields = new { title = "Delete a project for good", text = "Other words." } });

        Assert.StartsWith(
            $"""
            1 link is in doubt:
            - AC-1 Project deleted (acceptanceCriterion, draft) id: {Id(criterion)}
              verifies: REQ-1 Delete a project for good (requirement, draft) id: {Id(requirement)}
              last reviewed with version 1 of REQ-1, which is now at version 2

            """,
            await CallAsync("list_suspect_links", new { project = "SHOP" }));
        var older = await CallAsync("get_item", new { project = "SHOP", id = "REQ-1", version = 1 });
        Assert.StartsWith("This is version 1. The current one is version 2, draft.\n\nREQ-1 Delete a project\n(requirement, approved, ~)", older);
        Assert.Contains("First words.", older);
        Assert.DoesNotContain("Other words.", older);
        Assert.Contains("Other words.", await CallAsync("get_item", new { project = "SHOP", id = "REQ-1" }));

        Task<JsonElement> SetStatusAsync(string status) =>
            _ana.PutAsync($"{Items}/{Id(requirement)}/status", new { revision = Revision(requirement), status });
    }

    // AC-86
    [Fact]
    public async Task What_is_only_in_another_project_is_not_found()
    {
        await _ana.PostAsync("/v1/projects", new { key = "OTHER", name = "Other", workflow = new { name = "agents" } });
        var other = await _ana.PostAsync("/v1/projects/OTHER/items", new { type = "REQ", fields = new { title = "Elsewhere" } });

        foreach (var id in new[] { "REQ-1", Id(other), "REQ-42" })
        {
            var text = await CallAsync("get_item", new { project = "SHOP", id }, isError: true);
            Assert.StartsWith($"There is no item '{id}' in the project 'SHOP'.\nsearch_items finds items", text);
        }

        Assert.StartsWith("REQ-1 Elsewhere", await CallAsync("get_item", new { project = "OTHER", id = "REQ-1" }));
        Assert.EndsWith("The project has no items yet.", await CallAsync("describe_project", new { project = "SHOP" }));
    }

    [Fact]
    public async Task An_agent_learns_how_a_project_is_organised()
    {
        await RequirementAsync("One", path: "~/orders/new");
        await RequirementAsync("Two", path: "~/orders");
        await RequirementAsync("Three", path: "~/orders");

        Assert.Equal("- SHOP: Web shop (workflow agents, version 1)", await CallAsync("list_projects"));
        var text = await CallAsync("describe_project", new { project = "SHOP" });
        Assert.EndsWith("- ~/orders: 2\n- ~/orders/new: 1", text);
        Assert.Contains("- acceptanceCriterion (AC)\n", text);
        Assert.Contains("- verifies: from acceptanceCriterion to requirement.", text);
    }

    // AC-91
    [Fact]
    public async Task Without_a_valid_token_no_agent_gets_in()
    {
        foreach (var token in new[] { null, "wrong" })
        {
            var refused = await Assert.ThrowsAnyAsync<HttpRequestException>(() => ConnectAsync(token));
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }

        // The token of an agent that is already connected can end too.
        _server.Time.Advance(TimeSpan.FromDays(91));
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => CallAsync("list_projects"));
    }

    public async ValueTask DisposeAsync()
    {
        await _agent.DisposeAsync();
        await _server.DisposeAsync();
        _database.Dispose();
    }

    private static string Id(JsonElement item) => item.GetProperty("id").GetString()!;

    private static int Revision(JsonElement item) => item.GetProperty("revision").GetInt32();

    private Task<McpClient> ConnectAsync(string? token) => McpClient.CreateAsync(
        new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri("http://localhost/mcp"), TransportMode = HttpTransportMode.StreamableHttp },
            _server.ClientWith(token)),
        cancellationToken: Ct);

    private Task<JsonElement> RequirementAsync(string title, string path = "~", string? text = null, int? estimate = null) =>
        _ana.PostAsync(Items, new { type = "REQ", path, fields = new { title, text, estimate } });

    private Task<JsonElement> CriterionAsync(string title, JsonElement requirement, string then = "It works") =>
        _ana.PostAsync(Items, new { type = "AC", fields = new { title, then }, links = new { verifies = new[] { Id(requirement) } } });

    private async Task<string> CallAsync(string tool, object? arguments = null, bool isError = false)
    {
        var given = JsonSerializer.SerializeToElement(arguments ?? new { }).EnumerateObject()
            .ToDictionary(argument => argument.Name, argument => (object?)argument.Value);
        var answer = await _agent.CallToolAsync(tool, given, cancellationToken: Ct);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(answer.Content)).Text;
        Assert.True(isError == (answer.IsError ?? false), text);
        return text;
    }
}
