using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Wreq.Core.Users;

namespace Wreq.IntegrationTests;

/// <summary>End-to-end tests over HTTP with the real services and a real SQLite file (one per test).</summary>
public sealed class EndToEndTests : IDisposable
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"wreq-test-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public EndToEndTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.UseSetting("ConnectionStrings:Wreq", $"Data Source={_databasePath};Pooling=False"));
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Authorization = new("Bearer", SignInAsNewUser("ana@example.com", "Ana"));
    }

    private const string Password = "correct horse battery";

    /// <summary>Adds a user as the command does, and signs in over HTTP.</summary>
    private string SignInAsNewUser(string email, string name)
    {
        using var scope = _factory.Services.CreateScope();
        Assert.True(scope.ServiceProvider.GetRequiredService<IUserService>().AddAsync(new NewUser(email, name, Password)).GetAwaiter().GetResult().IsSuccess);
        return SignInAsync(email).GetAwaiter().GetResult();
    }

    private async Task<string> SignInAsync(string email)
    {
        var response = await _client.PostAsJsonAsync(new Uri("/sign-in", UriKind.Relative), new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("token").GetString()!;
    }

    private HttpClient ClientWith(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
        File.Delete(_databasePath);
    }

    private static string ExampleWorkflow() =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "examples", "wreq", "workflow.yaml"));

    private Task<HttpResponseMessage> UploadAsync(string yaml) =>
        _client.PostAsync(new Uri("/workflows", UriKind.Relative), new StringContent(yaml, Encoding.UTF8, "application/yaml"));

    [Fact]
    public async Task Upload_example_workflow_then_create_project()
    {
        var upload = await UploadAsync(ExampleWorkflow());
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        Assert.Equal("/workflows/wreq/1", upload.Headers.Location?.ToString());

        var again = await UploadAsync(ExampleWorkflow());
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);

        var create = await _client.PostAsJsonAsync(
            new Uri("/projects", UriKind.Relative),
            new { key = "WREQ", name = "wreq", workflow = new { name = "wreq" } });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        using var workflow = JsonDocument.Parse(await _client.GetStringAsync(new Uri("/projects/WREQ/workflow", UriKind.Relative)));
        var root = workflow.RootElement;
        Assert.Equal(1, root.GetProperty("version").GetInt32());
        var itemTypes = root.GetProperty("definition").GetProperty("itemTypes");
        Assert.Equal("requirement", itemTypes[0].GetProperty("name").GetString());
        Assert.Equal("enum", itemTypes[0].GetProperty("fields")[1].GetProperty("type").GetString());
    }

    [Fact]
    public async Task Item_types_of_a_project_list_the_document_types_of_its_workflow()
    {
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(ExampleWorkflow())).StatusCode);
        await _client.PostAsJsonAsync(
            new Uri("/projects", UriKind.Relative), new { key = "WREQ", name = "wreq", workflow = new { name = "wreq" } });

        using var all = JsonDocument.Parse(await _client.GetStringAsync(new Uri("/projects/WREQ/item-types", UriKind.Relative)));
        using var documents = JsonDocument.Parse(
            await _client.GetStringAsync(new Uri("/projects/WREQ/item-types?kind=document", UriKind.Relative)));

        Assert.Equal(10, all.RootElement.GetArrayLength());
        Assert.Equal(
            ["testStrategy", "testPlan", "testReport", "visionAndScope", "designDocument", "environments"],
            documents.RootElement.EnumerateArray().Select(t => t.GetProperty("name").GetString()));
        Assert.All(documents.RootElement.EnumerateArray(), t => Assert.Equal("document", t.GetProperty("kind").GetString()));
    }

    [Fact]
    public async Task Project_on_a_version_1_workflow_still_reads_its_item_types()
    {
        const string legacy = """
            schemaVersion: 1
            name: legacy
            itemTypes:
              requirement:
                prefix: REQ
                fields:
                  title: { type: string, required: true }
            statuses: [draft, approved]
            initialStatus: draft
            """;
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(legacy)).StatusCode);
        await _client.PostAsJsonAsync(
            new Uri("/projects", UriKind.Relative), new { key = "OLD", name = "old", workflow = new { name = "legacy" } });

        using var types = JsonDocument.Parse(await _client.GetStringAsync(new Uri("/projects/OLD/item-types", UriKind.Relative)));

        var requirement = types.RootElement.EnumerateArray().Single();
        Assert.Equal("item", requirement.GetProperty("kind").GetString());
        Assert.Equal(["draft", "approved"], requirement.GetProperty("statuses").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal("draft", requirement.GetProperty("initialStatus").GetString());
    }

    /// <summary>The text an MCP tool answers with.</summary>
    private static async Task<string> CallAsync(McpClient mcp, string tool, params (string Name, object? Value)[] arguments)
    {
        var result = await mcp.CallToolAsync(tool, arguments.ToDictionary(a => a.Name, a => a.Value));
        Assert.NotEqual(true, result.IsError);
        return Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
    }

    // AC-81, AC-82, AC-84, AC-85
    [Fact]
    public async Task An_agent_finds_a_requirement_reads_its_criteria_and_sees_what_a_change_put_in_doubt()
    {
        await UploadAsync(ExampleWorkflow());
        await _client.PostAsJsonAsync(new Uri("/projects", UriKind.Relative), new { key = "WREQ", name = "wreq", workflow = new { name = "wreq" } });
        var requirement = await CreateItemAsync(new
        {
            type = "REQ",
            path = "~/functional/projects",
            fields = new { title = "Delete a project", kind = "functional", text = "Everything in it goes." },
        });
        await CreateItemAsync(new { type = "REQ", fields = new { title = "Create a project", kind = "functional", text = "With a key." } });
        await CreateItemAsync(new
        {
            type = "AC",
            fields = new { title = "Its items are gone", given = "A project", when = "It is deleted", then = "Its items are gone too" },
            links = new { verifies = new[] { requirement } },
        });
        await using var mcp = await McpClient.CreateAsync(new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri(_client.BaseAddress!, "/mcp") }, _client));

        Assert.Contains("- WREQ: wreq", await CallAsync(mcp, "list_projects"), StringComparison.Ordinal);
        Assert.Contains("- ~/functional/projects: 1", await CallAsync(mcp, "describe_project", ("project", "WREQ")), StringComparison.Ordinal);

        var found = await CallAsync(mcp, "search_items", ("project", "WREQ"), ("text", "PROJECT delete"), ("type", "requirement"));
        Assert.StartsWith("1 item found.", found, StringComparison.Ordinal);
        Assert.Contains($"- Delete a project (requirement, draft, ~/functional/projects) id: {requirement}", found, StringComparison.Ordinal);

        var item = await CallAsync(mcp, "get_item", ("project", "WREQ"), ("id", requirement));
        Assert.Contains("<text>\nEverything in it goes.\n</text>", item, StringComparison.Ordinal);
        Assert.Contains("<then>\nIts items are gone too\n</then>", item, StringComparison.Ordinal);
        Assert.StartsWith("No link is suspect", await CallAsync(mcp, "list_suspect_links", ("project", "WREQ")), StringComparison.Ordinal);

        await _client.PutAsJsonAsync(new Uri($"/projects/WREQ/items/{requirement}/status", UriKind.Relative), new { revision = 1, status = "approved" });
        var change = await _client.PutAsJsonAsync(
            new Uri($"/projects/WREQ/items/{requirement}", UriKind.Relative),
            new { revision = 2, fields = new { title = "Delete a project", kind = "functional", text = "Only an empty one." } });
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);

        Assert.Contains("last reviewed against version 1, now version 2", await CallAsync(mcp, "list_suspect_links", ("project", "WREQ")), StringComparison.Ordinal);
        Assert.Contains("Only an empty one.", await CallAsync(mcp, "get_item", ("project", "WREQ"), ("id", requirement)), StringComparison.Ordinal);
        var old = await CallAsync(mcp, "get_item", ("project", "WREQ"), ("id", requirement), ("version", 1));
        Assert.Contains("Everything in it goes.", old, StringComparison.Ordinal);
        Assert.Contains("- status: approved", old, StringComparison.Ordinal);
    }

    private async Task<string> CreateItemAsync(object body)
    {
        var response = await _client.PostAsJsonAsync(new Uri("/projects/WREQ/items", UriKind.Relative), body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var item = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return item.RootElement.GetProperty("id").GetString()!;
    }

    private async Task<string[]> SearchAsync(string query)
    {
        using var found = JsonDocument.Parse(await _client.GetStringAsync(new Uri($"/projects/WREQ/items?{query}", UriKind.Relative)));
        return [.. found.RootElement.EnumerateArray().Select(i => i.GetProperty("fields").GetProperty("title").GetString()!)];
    }

    [Fact]
    public async Task Items_are_created_updated_and_found_by_type_path_and_field()
    {
        await UploadAsync(ExampleWorkflow());
        await _client.PostAsJsonAsync(new Uri("/projects", UriKind.Relative), new { key = "WREQ", name = "wreq", workflow = new { name = "wreq" } });

        var pin = await CreateItemAsync(new
        {
            type = "REQ", path = "~/requirements/functional",
            fields = new { title = "Pin", kind = "functional", priority = "must", estimate = 3, text = "Pinned." },
        });
        await CreateItemAsync(new
        {
            type = "requirement", path = "~/requirements/constraints",
            fields = new { title = "Local", kind = "constraint", text = "Runs locally." },
        });
        await CreateItemAsync(new { type = "TP", fields = new { title = "Plan", text = "# Test plan" } });

        Assert.Equal(["Pin"], await SearchAsync("REQ:field.kind=functional"));
        Assert.Equal(["Pin", "Local"], await SearchAsync("path=~/requirements"));
        Assert.Equal(["Plan"], await SearchAsync("kind=document"));
        Assert.Equal(["Pin"], await SearchAsync("*:field.estimate=3"));

        var update = await _client.PutAsJsonAsync(
            new Uri($"/projects/WREQ/items/{pin}", UriKind.Relative),
            new { revision = 1, path = "~/requirements/core", fields = new { title = "Pin v2", kind = "constraint", text = "Changed." } });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        using var item = JsonDocument.Parse(await _client.GetStringAsync(new Uri($"/projects/WREQ/items/{pin}", UriKind.Relative)));
        Assert.Equal("~/requirements/core", item.RootElement.GetProperty("path").GetString());
        Assert.Equal("draft", item.RootElement.GetProperty("status").GetString());
        Assert.False(item.RootElement.GetProperty("fields").TryGetProperty("estimate", out _));
        Assert.Equal(["Pin v2", "Local"], await SearchAsync("REQ:field.kind=constraint"));
    }

    [Fact]
    public async Task Links_connect_items_in_the_direction_the_workflow_allows()
    {
        await UploadAsync(ExampleWorkflow());
        await _client.PostAsJsonAsync(new Uri("/projects", UriKind.Relative), new { key = "WREQ", name = "wreq", workflow = new { name = "wreq" } });
        var requirement = await CreateItemAsync(new { type = "REQ", fields = new { title = "Pin", kind = "functional", text = "Pinned." } });
        var second = await CreateItemAsync(new { type = "REQ", fields = new { title = "Keep", kind = "functional", text = "Kept." } });
        var fields = new { title = "Pinned", given = "g", when = "w", then = "t" };
        var links = new Uri("/projects/WREQ/links", UriKind.Relative);

        // AC-53: the example workflow requires an acceptance criterion to verify a requirement.
        var unlinked = await _client.PostAsJsonAsync(new Uri("/projects/WREQ/items", UriKind.Relative), new { type = "AC", fields });
        Assert.Equal(HttpStatusCode.BadRequest, unlinked.StatusCode);
        Assert.Empty(await SearchAsync("type=AC"));

        // AC-52: created together with its link.
        var criterion = await CreateItemAsync(new { type = "AC", fields, links = new { verifies = new[] { requirement } } });
        using var list = JsonDocument.Parse(await _client.GetStringAsync(new Uri($"/projects/WREQ/links?item={requirement}", UriKind.Relative)));
        var link = list.RootElement.EnumerateArray().Single();
        Assert.Equal(criterion, link.GetProperty("from").GetProperty("id").GetString());
        Assert.False(link.GetProperty("suspect").GetBoolean());

        var created = await _client.PostAsJsonAsync(links, new { type = "verifies", from = criterion, to = second });
        var duplicate = await _client.PostAsJsonAsync(links, new { type = "verifies", from = criterion, to = second });
        var reversed = await _client.PostAsJsonAsync(links, new { type = "verifies", from = requirement, to = criterion });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, reversed.StatusCode);

        // AC-54: one of the two can go, the last one has to stay.
        var removed = await _client.DeleteAsync(new Uri($"/projects/WREQ/links/{link.GetProperty("id").GetString()}", UriKind.Relative));
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.DeleteAsync(created.Headers.Location)).StatusCode);
        using var left = JsonDocument.Parse(await _client.GetStringAsync(links));
        Assert.Equal(second, left.RootElement.EnumerateArray().Single().GetProperty("to").GetProperty("id").GetString());
    }

    // AC-92
    [Fact]
    public async Task Every_change_is_recorded_with_the_user_who_made_it()
    {
        await UploadAsync(ExampleWorkflow());
        await _client.PostAsJsonAsync(new Uri("/projects", UriKind.Relative), new { key = "WREQ", name = "wreq", workflow = new { name = "wreq" } });
        var requirement = await CreateItemAsync(new { type = "REQ", fields = new { title = "First", kind = "functional", text = "t" } });
        await CreateItemAsync(new
        {
            type = "AC", fields = new { title = "Pinned", given = "g", when = "w", then = "t" }, links = new { verifies = new[] { requirement } },
        });
        var item = new Uri($"/projects/WREQ/items/{requirement}", UriKind.Relative);
        using var ben = ClientWith(SignInAsNewUser("ben@example.com", "Ben"));

        await ben.PutAsJsonAsync(new Uri($"{item}/status", UriKind.Relative), new { revision = 1, status = "approved" });
        Assert.Equal(("Ana", "Ben"), Names(await _client.GetStringAsync(item), "createdBy", "updatedBy"));
        await ben.PutAsJsonAsync(item, new { revision = 2, fields = new { title = "Second", kind = "functional", text = "t" } });
        await ben.PutAsJsonAsync(new Uri($"{item}/status", UriKind.Relative), new { revision = 3, status = "approved" });

        using var versions = JsonDocument.Parse(await _client.GetStringAsync(new Uri($"{item}/versions", UriKind.Relative)));
        Assert.Equal(["Ana", "Ben"], versions.RootElement.EnumerateArray().Select(v => v.GetProperty("createdBy").GetProperty("name").GetString()));
        using var links = JsonDocument.Parse(await _client.GetStringAsync(new Uri("/projects/WREQ/links", UriKind.Relative)));
        var link = links.RootElement[0].GetProperty("id").GetString();
        var review = await ben.PutAsJsonAsync(new Uri($"/projects/WREQ/links/{link}/review", UriKind.Relative), new { version = 2 });
        Assert.Equal(("Ana", "Ben"), Names(await review.Content.ReadAsStringAsync(), "createdBy", "reviewedBy"));
        foreach (var path in new[] { $"{item}", $"{item}/versions/2", "/projects/WREQ/links" })
        {
            Assert.DoesNotContain("example.com", await _client.GetStringAsync(new Uri(path, UriKind.Relative)), StringComparison.Ordinal);
        }

        static (string?, string?) Names(string json, string first, string second)
        {
            using var body = JsonDocument.Parse(json);
            return (body.RootElement.GetProperty(first).GetProperty("name").GetString(), body.RootElement.GetProperty(second).GetProperty("name").GetString());
        }
    }

    // AC-93, AC-94, AC-97, AC-98
    [Fact]
    public async Task Sign_ins_and_tokens_stop_working_when_they_should()
    {
        var (projects, tokens) = (new Uri("/projects", UriKind.Relative), new Uri("/account/tokens", UriKind.Relative));
        using var second = ClientWith(await SignInAsync("ana@example.com"));
        async Task<(HttpClient Client, string Id)> CreateTokenAsync()
        {
            using var body = JsonDocument.Parse(await (await _client.PostAsJsonAsync(tokens, new { name = "Agent" })).Content.ReadAsStringAsync());
            return (ClientWith(body.RootElement.GetProperty("token").GetString()!), body.RootElement.GetProperty("id").GetString()!);
        }

        async Task<HttpStatusCode> ReadAsync(HttpClient client) => (await client.GetAsync(projects)).StatusCode;
        var (withdrawn, id) = await CreateTokenAsync();
        var (agent, _) = await CreateTokenAsync();

        // An agent reads, but changes nothing. Its token works until it is withdrawn.
        Assert.Equal(HttpStatusCode.OK, await ReadAsync(withdrawn));
        Assert.Equal(HttpStatusCode.Forbidden, (await withdrawn.PostAsJsonAsync(projects, new { key = "X", name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(new Uri($"/account/tokens/{id}", UriKind.Relative))).StatusCode);
        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.OK), (await ReadAsync(withdrawn), await ReadAsync(agent)));

        // Signing out ends one sign-in, a new password all of them, but not the tokens of agents.
        using (var third = ClientWith(await SignInAsync("ana@example.com")))
        {
            await third.PostAsync(new Uri("/sign-out", UriKind.Relative), null);
            Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.OK), (await ReadAsync(third), await ReadAsync(second)));
        }

        var change = await _client.PutAsJsonAsync(
            new Uri("/account/password", UriKind.Relative), new { currentPassword = Password, newPassword = "another password" });
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.OK), (await ReadAsync(_client), await ReadAsync(second), await ReadAsync(agent)));

        // An inactive user has nothing left.
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IUserService>().SetActiveAsync("ana@example.com", false);
        Assert.Equal(HttpStatusCode.Unauthorized, await ReadAsync(agent));
        withdrawn.Dispose();
        agent.Dispose();
    }

    // AC-102
    [Fact]
    public async Task Neither_passwords_nor_tokens_are_in_the_database()
    {
        var token = await SignInAsync("ana@example.com");

        var files = Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(_databasePath) + "*");
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var content = Encoding.Latin1.GetString(await File.ReadAllBytesAsync(file));
            Assert.DoesNotContain(Password, content, StringComparison.Ordinal);
            Assert.DoesNotContain(token, content, StringComparison.Ordinal);
        }

        Assert.Contains(TokenSecret.Hash(token), string.Concat(files.Select(f => Encoding.Latin1.GetString(File.ReadAllBytes(f)))), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Validate_example_workflow_stores_nothing()
    {
        var response = await _client.PostAsync(
            new Uri("/workflows/validate", UriKind.Relative), new StringContent(ExampleWorkflow(), Encoding.UTF8, "application/yaml"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(body.RootElement.GetProperty("valid").GetBoolean());
        Assert.Equal(10, body.RootElement.GetProperty("definition").GetProperty("itemTypes").GetArrayLength());
        Assert.Equal("[]", await _client.GetStringAsync(new Uri("/workflows", UriKind.Relative)));
    }

    [Fact]
    public async Task Validate_broken_yaml_reports_the_location()
    {
        var response = await _client.PostAsync(
            new Uri("/workflows/validate", UriKind.Relative), new StringContent("name: [unclosed\n", Encoding.UTF8, "application/yaml"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.StartsWith("(line ", problem.RootElement.GetProperty("errors").EnumerateObject().Single().Name, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Invalid_workflow_returns_validation_problem_with_paths()
    {
        var response = await UploadAsync("schemaVersion: 1\nname: broken\n");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("workflow.invalid", problem.RootElement.GetProperty("code").GetString());
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("itemTypes", out _));
    }

    [Fact]
    public async Task Unknown_project_returns_404_problem()
    {
        var response = await _client.GetAsync(new Uri("/projects/NOPE", UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Duplicate_project_key_returns_409()
    {
        await UploadAsync(ExampleWorkflow());
        var body = new { key = "WREQ", name = "wreq", workflow = new { name = "wreq" } };
        await _client.PostAsJsonAsync(new Uri("/projects", UriKind.Relative), body);

        var response = await _client.PostAsJsonAsync(new Uri("/projects", UriKind.Relative), body);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    // AC-78, AC-80
    [Fact]
    public async Task Deleted_project_is_gone_and_its_key_can_be_used_again()
    {
        await UploadAsync(ExampleWorkflow());
        var body = new { key = "WREQ", name = "wreq", workflow = new { name = "wreq" } };
        await _client.PostAsJsonAsync(new Uri("/projects", UriKind.Relative), body);
        var requirement = await CreateItemAsync(new { type = "REQ", fields = new { title = "First", kind = "functional", text = "t" } });
        await CreateItemAsync(new
        {
            type = "AC", fields = new { title = "Pinned", given = "g", when = "w", then = "t" }, links = new { verifies = new[] { requirement } },
        });

        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(new Uri("/projects/WREQ", UriKind.Relative))).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(new Uri("/projects/WREQ/items", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync(new Uri("/projects/WREQ", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await _client.PostAsJsonAsync(new Uri("/projects", UriKind.Relative), body)).StatusCode);
        Assert.Equal("[]", await _client.GetStringAsync(new Uri("/projects/WREQ/items", UriKind.Relative)));
    }

    // AC-1..AC-4, AC-45..AC-48, AC-50, AC-51, AC-56..AC-58, AC-71, AC-77
    [Fact]
    public async Task Editing_an_approved_item_adds_a_version_and_makes_its_link_suspect_until_reviewed()
    {
        await UploadAsync(ExampleWorkflow());
        await _client.PostAsJsonAsync(new Uri("/projects", UriKind.Relative), new { key = "WREQ", name = "wreq", workflow = new { name = "wreq" } });
        var requirement = await CreateItemAsync(new { type = "REQ", fields = new { title = "First", kind = "functional", text = "t" } });
        await CreateItemAsync(new
        {
            type = "AC", fields = new { title = "Pinned", given = "g", when = "w", then = "t" }, links = new { verifies = new[] { requirement } },
        });

        Assert.Equal((1, "draft"), await PutAsync("", new { revision = 1, fields = new { title = "Draft edit", kind = "functional", text = "t" } }));
        Assert.False(await SuspectAsync());
        await AssertStaleAsync("", new { revision = 1, fields = new { title = "Stale", kind = "functional", text = "t" } });
        Assert.Equal((1, "approved"), await PutAsync("/status", new { revision = 2, status = "approved" }));
        Assert.False(await SuspectAsync());
        Assert.Equal((2, "draft"), await PutAsync("", new { revision = 3, fields = new { title = "Second", kind = "functional", text = "t" } }));
        Assert.True(await SuspectAsync());

        await AssertStaleAsync("", new { revision = 3, fields = new { title = "Stale", kind = "functional", text = "t" } });
        await AssertStaleAsync("/status", new { revision = 3, status = "approved" });

        using var versions = JsonDocument.Parse(await _client.GetStringAsync(ItemUri("/versions")));
        Assert.Equal(["approved", "draft"], versions.RootElement.EnumerateArray().Select(v => v.GetProperty("status").GetString()));
        using var old = JsonDocument.Parse(await _client.GetStringAsync(ItemUri("/versions/1")));
        Assert.Equal("Draft edit", old.RootElement.GetProperty("fields").GetProperty("title").GetString());

        var unknown = await _client.PutAsJsonAsync(ItemUri("/status"), new { revision = 4, status = "done" });
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(ItemUri("/versions/3"))).StatusCode);

        // The new version has to leave draft before the link can be reviewed, and only that version counts.
        using var suspects = JsonDocument.Parse(await _client.GetStringAsync(new Uri("/projects/WREQ/links?suspect=true", UriKind.Relative)));
        var review = new Uri($"/projects/WREQ/links/{suspects.RootElement[0].GetProperty("id").GetString()}/review", UriKind.Relative);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PutAsJsonAsync(review, new { version = 2 })).StatusCode);
        Assert.Equal((2, "approved"), await PutAsync("/status", new { revision = 4, status = "approved" }));
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PutAsJsonAsync(review, new { version = 1 })).StatusCode);
        Assert.True(await SuspectAsync());
        Assert.Equal(HttpStatusCode.OK, (await _client.PutAsJsonAsync(review, new { version = 2 })).StatusCode);
        Assert.False(await SuspectAsync());
        Assert.Equal("[]", await _client.GetStringAsync(new Uri("/projects/WREQ/links?suspect=true", UriKind.Relative)));

        // Setting the item back to draft does not open the reviewed version for overwriting; the version after it is a normal draft.
        Assert.Equal((2, "draft"), await PutAsync("/status", new { revision = 5, status = "draft" }));
        Assert.False(await SuspectAsync());
        Assert.Equal((3, "draft"), await PutAsync("", new { revision = 6, fields = new { title = "Third", kind = "functional", text = "t" } }));
        Assert.True(await SuspectAsync());
        Assert.Equal((3, "draft"), await PutAsync("", new { revision = 7, fields = new { title = "Third again", kind = "functional", text = "t" } }));
        using var reviewed = JsonDocument.Parse(await _client.GetStringAsync(ItemUri("/versions/2")));
        Assert.Equal("Second", reviewed.RootElement.GetProperty("fields").GetProperty("title").GetString());

        Uri ItemUri(string rest) => new($"/projects/WREQ/items/{requirement}{rest}", UriKind.Relative);

        async Task<(int, string?)> PutAsync(string rest, object body)
        {
            var response = await _client.PutAsJsonAsync(ItemUri(rest), body);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var item = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return (item.RootElement.GetProperty("version").GetInt32(), item.RootElement.GetProperty("status").GetString());
        }

        async Task AssertStaleAsync(string rest, object body)
        {
            var response = await _client.PutAsJsonAsync(ItemUri(rest), body);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        async Task<bool> SuspectAsync()
        {
            using var links = JsonDocument.Parse(await _client.GetStringAsync(new Uri("/projects/WREQ/links", UriKind.Relative)));
            return links.RootElement.EnumerateArray().Single().GetProperty("suspect").GetBoolean();
        }
    }
}
