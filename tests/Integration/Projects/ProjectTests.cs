using System.Net;
using System.Text;
using System.Text.Json;

namespace Wreq.Integration.Tests.Projects;

public sealed class ProjectTests : IAsyncLifetime
{
    private const string Small = """
        # A workflow for tests
        schemaVersion: 2
        name: small
        itemTypes:
          requirement:
            prefix: REQ
            fields:
              title: { type: string, required: true }
            statuses: [draft, approved]
            initialStatus: draft
        """;

    private static readonly string _changed = Small.Replace("approved", "done");

    private readonly Database _database = new();
    private readonly WreqServer _server;
    private HttpClient _ana = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ProjectTests() => _server = new WreqServer(_database);

    public async ValueTask InitializeAsync()
    {
        await _database.AddUserAsync("ana@example.org", "Ana");
        _ana = _server.ClientWith(await _server.SignInAsync("ana@example.org"));
    }

    // AC-6, AC-8, AC-9, AC-59, AC-60
    [Fact]
    public async Task Every_version_of_a_workflow_stays_as_it_was()
    {
        Assert.Equal(1, (await UploadAsync(Small, HttpStatusCode.Created)).GetProperty("version").GetInt32());
        Assert.Equal(1, (await UploadAsync(Small.ReplaceLineEndings("\r\n"), HttpStatusCode.OK)).GetProperty("version").GetInt32());
        var first = await GetAsync("/v1/workflows/small/1");

        _server.Time.Advance(TimeSpan.FromHours(1));
        Assert.Equal(2, (await UploadAsync(_changed, HttpStatusCode.Created)).GetProperty("version").GetInt32());
        Assert.Equal(1, (await UploadAsync(Small.Replace("small", "another"), HttpStatusCode.Created)).GetProperty("version").GetInt32());
        // Only the latest version counts: going back to an older file is a change, too.
        Assert.Equal(3, (await UploadAsync(Small, HttpStatusCode.Created)).GetProperty("version").GetInt32());

        Assert.Equal(first.ToString(), (await GetAsync("/v1/workflows/small/1")).ToString());
        Assert.Equal("Ana", first.GetProperty("createdBy").GetProperty("name").GetString());
        Assert.Contains("done", (await GetAsync("/v1/workflows/small/2")).ToString());
        Assert.Equal(
            ["another 1", "small 1", "small 2", "small 3"],
            (await GetAsync("/v1/workflows")).GetProperty("items").EnumerateArray()
                .Select(w => $"{w.GetProperty("name")} {w.GetProperty("version")}"));
    }

    // AC-7, AC-10, AC-17
    [Fact]
    public async Task Nothing_is_stored_by_a_check_or_by_a_file_that_is_refused()
    {
        await SendAsync("/v1/workflows/validate", Small, HttpStatusCode.OK);
        await SendAsync("/v1/workflows/validate", "name: small", HttpStatusCode.BadRequest);
        await UploadAsync("name: small", HttpStatusCode.BadRequest);
        await UploadAsync(Small + "\n#" + new string('x', 256 * 1024), HttpStatusCode.RequestEntityTooLarge);

        Assert.Equal(0, await _database.ExecuteAsync("SELECT COUNT(*) FROM Workflows"));
    }

    [Fact]
    public async Task Uploads_at_the_same_moment_never_share_a_version()
    {
        await UploadAsync(Small, HttpStatusCode.Created);

        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(i =>
            _ana.PostAsync("/v1/workflows", Yaml($"{Small}\n# {i}"), Ct)));

        var stored = answers.Count(answer => answer.StatusCode == HttpStatusCode.Created);
        Assert.All(answers, answer => Assert.Contains(answer.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }));
        Assert.True(stored >= 1);
        Assert.Equal(stored + 1, await _database.ExecuteAsync("SELECT MAX(Version) FROM Workflows"));
    }

    // AC-5, AC-18, AC-61
    [Fact]
    public async Task A_project_keeps_the_version_it_started_with()
    {
        await UploadAsync(Small, HttpStatusCode.Created);
        await CreateAsync("OLD", HttpStatusCode.Created);
        await UploadAsync(_changed, HttpStatusCode.Created);
        await CreateAsync("NEW", HttpStatusCode.Created);

        Assert.Equal(1, await VersionOfAsync("OLD"));
        Assert.Equal(2, await VersionOfAsync("NEW"));
        Assert.Contains("approved", (await GetAsync("/v1/projects/OLD/workflow")).ToString());
        Assert.Contains("approved", (await GetAsync("/v1/projects/OLD/item-types")).ToString());
        Assert.Contains("done", (await GetAsync("/v1/projects/NEW/workflow")).ToString());
        Assert.Equal(["NEW", "OLD"], (await GetAsync("/v1/projects")).GetProperty("items").EnumerateArray()
            .Select(project => project.GetProperty("key").GetString()));

        async Task<int> VersionOfAsync(string key) =>
            (await GetAsync($"/v1/projects/{key}")).GetProperty("workflow").GetProperty("version").GetInt32();
    }

    // AC-19
    [Fact]
    public async Task A_key_belongs_to_one_project()
    {
        await UploadAsync(Small, HttpStatusCode.Created);
        await CreateAsync("SHOP", HttpStatusCode.Created, "First");

        var problem = await CreateAsync("SHOP", HttpStatusCode.Conflict, "Second");

        Assert.Equal("project.keyTaken", problem.GetProperty("code").GetString());
        Assert.Contains("already a project", problem.GetProperty("errors").GetProperty("key")[0].GetString());
        Assert.Equal("First", (await GetAsync("/v1/projects/SHOP")).GetProperty("name").GetString());
    }

    // AC-79 and AC-80, so far without items
    [Fact]
    public async Task A_deleted_project_leaves_the_others_and_the_workflow_and_frees_its_key()
    {
        await UploadAsync(Small, HttpStatusCode.Created);
        await CreateAsync("SHOP", HttpStatusCode.Created);
        await CreateAsync("OTHER", HttpStatusCode.Created);

        Assert.Equal(HttpStatusCode.NoContent, (await _ana.DeleteAsync("/v1/projects/SHOP", Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await _ana.GetAsync("/v1/projects/SHOP", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _ana.DeleteAsync("/v1/projects/SHOP", Ct)).StatusCode);
        await GetAsync("/v1/projects/OTHER");
        await GetAsync("/v1/workflows/small/1");
        await CreateAsync("SHOP", HttpStatusCode.Created);
    }

    // AC-97, as far as there is something to change
    [Fact]
    public async Task An_agent_reads_projects_but_changes_nothing()
    {
        await UploadAsync(Small, HttpStatusCode.Created);
        await CreateAsync("SHOP", HttpStatusCode.Created);
        var agent = _server.ClientWith(await _server.CreateAgentTokenAsync(await _server.SignInAsync("ana@example.org")));

        Assert.Equal(HttpStatusCode.OK, (await agent.GetAsync("/v1/projects/SHOP", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await agent.PostAsync("/v1/workflows/validate", Yaml(Small), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.DeleteAsync("/v1/projects/SHOP", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.PostAsync("/v1/workflows", Yaml(_changed), Ct)).StatusCode);

        Assert.Equal(1, await _database.ExecuteAsync("SELECT COUNT(*) FROM Projects"));
        Assert.Equal(1, await _database.ExecuteAsync("SELECT COUNT(*) FROM Workflows"));
    }

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        _database.Dispose();
    }

    private static StringContent Yaml(string file) => new(file, Encoding.UTF8, "application/yaml");

    private Task<JsonElement> UploadAsync(string file, HttpStatusCode expected) => SendAsync("/v1/workflows", file, expected);

    private async Task<JsonElement> SendAsync(string address, string file, HttpStatusCode expected) =>
        await ReadAsync(await _ana.PostAsync(address, Yaml(file), Ct), expected);

    private async Task<JsonElement> CreateAsync(string key, HttpStatusCode expected, string name = "Web shop") => await ReadAsync(
        await _ana.PostAsJsonAsync("/v1/projects", new { key, name, workflow = new { name = "small" } }, Ct), expected);

    private async Task<JsonElement> GetAsync(string address) => await ReadAsync(await _ana.GetAsync(address, Ct), HttpStatusCode.OK);

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage answer, HttpStatusCode expected)
    {
        Assert.Equal(expected, answer.StatusCode);
        return await answer.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }
}
