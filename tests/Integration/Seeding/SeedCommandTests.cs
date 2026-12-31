using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Wreq.Integration.Tests.Links;

namespace Wreq.Integration.Tests.Seeding;

public sealed class SeedCommandTests : IDisposable
{
    private const string Seed = """
        project: { key: SHOP, name: Web shop, workflow: { name: linked } }
        items:
          - { id: AC-3, type: AC, title: { file: docs/title.md } }
          - { id: REQ-6, type: requirement, status: approved, path: ~/orders, title: Six }
          - { id: REQ-9, type: requirement, title: Nine }
        links:
          - { type: verifies, from: AC-3, to: REQ-6 }
          - { type: mentions, from: REQ-9, to: REQ-6 }
        """;

    private readonly Database _database = new();

    // AC-72, AC-75, AC-114, AC-115
    [Fact]
    public async Task A_project_is_made_from_a_seed_file()
    {
        await SeedWorkflowAsync();
        Write("docs/title.md", "Checks six\r\n\r\n");

        var (code, output, error) = await _database.RunAsync(["seed-data", Write("seed.yaml", Seed)]);

        Assert.True(code == 0, error);
        Assert.Contains("The project SHOP was created, with 3 items and 2 links.", output);
        Assert.Contains($"Database: {_database.Path}", output);
        await using var server = new WreqServer(_database);
        var ana = await ApiUser.SignInAsync(server, _database, "Ana");
        var items = await ListAsync(ana, "items");
        Assert.Equal(
            ["AC-3 Checks six ~ draft 1 True", "REQ-6 Six ~/orders approved 1 False", "REQ-9 Nine ~ draft 1 True"],
            items.Select(i => $"{i.GetProperty("number")} {i.GetProperty("fields").GetProperty("title")} {i.GetProperty("path")} "
                + $"{i.GetProperty("status")} {i.GetProperty("version")} {i.GetProperty("versionOpen")}"));
        Assert.All(items, i => Assert.Equal("Seed files", i.GetProperty("createdBy").GetProperty("name").GetString()));
        Assert.Equal(
            ["verifies AC-3 REQ-6 1 False", "mentions REQ-9 REQ-6 1 False"],
            (await ListAsync(ana, "links")).Select(l => $"{l.GetProperty("type")} {l.GetProperty("from").GetProperty("number")} "
                + $"{l.GetProperty("to").GetProperty("number")} {l.GetProperty("reviewedVersion")} {l.GetProperty("suspect")}"));

        var six = $"items/{items[1].GetProperty("id")}";
        var change = Assert.Single(await ListAsync(ana, $"{six}/status-changes"));
        Assert.Equal(
            "1 draft approved Seed files",
            $"{change.GetProperty("version")} {change.GetProperty("from")} {change.GetProperty("to")} {change.GetProperty("changedBy").GetProperty("name")}");
        Assert.Empty(await ListAsync(ana, $"items/{items[2].GetProperty("id")}/status-changes"));
        var changed = await ana.PutAsync($"/v1/projects/SHOP/{six}", new { revision = 1, fields = new { title = "Changed" } });
        Assert.Equal((2, "draft"), (changed.GetProperty("version").GetInt32(), changed.GetProperty("status").GetString()));
        Assert.Equal("verifies", Assert.Single(await ListAsync(ana, "links?suspect=true")).GetProperty("type").GetString());
        var added = await ana.PostAsync("/v1/projects/SHOP/items", new { type = "REQ", fields = new { title = "New" } });
        Assert.Equal("REQ-10", added.GetProperty("number").GetString());
    }

    // AC-39, AC-73, AC-76, AC-116
    [Theory]
    [InlineData("title: Nine", "title: \"\"", "items.REQ-9.fields.title: Required.")]
    [InlineData("id: REQ-9", "id: AC-5", "items.AC-5.id: ")]
    [InlineData("id: REQ-9", "id: REQ-6", "The id REQ-6 is there twice.")]
    [InlineData("name: linked", "name: other", "Upload it first.")]
    [InlineData("docs/title.md", "../secrets.md", "items.AC-3.fields.title: '../secrets.md' is outside of the folder")]
    public async Task A_file_with_a_mistake_stores_nothing(string part, string replacement, string message)
    {
        await SeedWorkflowAsync();
        Write("docs/title.md", "Checks six");
        File.WriteAllText(_database.PathOf("secrets.md"), "Secret");

        var (code, output, error) = await _database.RunAsync(["seed-data", Write("seed.yaml", Seed.Replace(part, replacement))]);

        Assert.Equal((1, ""), (code, output));
        Assert.Contains(message, error);
        Assert.DoesNotContain("Secret", error);
        Assert.Equal((0, 0), (await CountAsync("Projects"), await CountAsync("Items")));
    }

    // AC-40
    [Fact]
    public async Task A_project_that_has_items_stays_as_it_is()
    {
        await SeedWorkflowAsync();
        Write("docs/title.md", "Checks six");
        var file = Write("seed.yaml", Seed);
        Assert.Equal(0, (await _database.RunAsync(["seed-data", file])).Code);

        var (code, _, error) = await _database.RunAsync(["seed-data", file]);

        Assert.Equal(1, code);
        Assert.Contains("already has items", error);
        Assert.Equal((3, 2), (await CountAsync("Items"), await CountAsync("Links")));
    }

    [Fact]
    public async Task An_empty_project_is_filled()
    {
        await SeedWorkflowAsync();
        Write("docs/title.md", "Checks six");
        await using var server = new WreqServer(_database);
        var ana = await ApiUser.SignInAsync(server, _database, "Ana");
        await ana.PostAsync("/v1/projects", new { key = "SHOP", name = "The shop", workflow = new { name = "linked" } });

        var (code, output, error) = await _database.RunAsync(["seed-data", Write("seed.yaml", Seed)]);

        Assert.True(code == 0, error);
        Assert.Contains("The project SHOP was filled", output);
        Assert.Equal("The shop", (await ana.GetAsync("/v1/projects/SHOP")).GetProperty("name").GetString());
        Assert.Equal(3, (await ListAsync(ana, "items")).Count);
    }

    // AC-38
    [Fact]
    public async Task The_same_workflow_is_stored_only_once()
    {
        var file = Write("workflow.yaml", LinkTests.Workflow);

        var first = await _database.RunAsync(["seed-workflow", file]);
        var second = await _database.RunAsync(["seed-workflow", file]);
        Write("workflow.yaml", LinkTests.Workflow.Replace("REQ", "RQ"));
        var third = await _database.RunAsync(["seed-workflow", file]);

        Assert.Equal((0, 0, 0), (first.Code, second.Code, third.Code));
        Assert.Contains("'linked' was stored as version 1", first.Out);
        Assert.Contains($"Database: {_database.Path}", first.Out);
        Assert.Contains("'linked' is unchanged", second.Out);
        Assert.Contains("'linked' was stored as version 2", third.Out);
        Assert.Equal((2, 1), (await CountAsync("Workflows"), await CountAsync("Users")));
    }

    [Fact]
    public async Task A_workflow_file_is_checked_like_an_upload()
    {
        var broken = await _database.RunAsync(["seed-workflow", Write("a.yaml", LinkTests.Workflow.Replace("prefix: AC", "prefix: REQ"))]);
        var large = await _database.RunAsync(["seed-workflow", Write("b.yaml", LinkTests.Workflow + "\n#" + new string('x', 256 * 1024))]);

        Assert.Equal((1, 1), (broken.Code, large.Code));
        Assert.Contains("itemTypes.acceptanceCriterion.prefix: ", broken.Error);
        Assert.Contains("too large", large.Error);
        Assert.Equal((0, 0), (await CountAsync("Workflows"), await CountAsync("Users")));
    }

    [Theory]
    [InlineData("seed-workflow")]
    [InlineData("seed-data")]
    public async Task Without_the_file_no_database_is_made(string command)
    {
        var (code, _, error) = await _database.RunAsync([command, _database.PathOf("none.yaml")]);

        Assert.Equal(2, code);
        Assert.Contains($"There is no file {_database.PathOf("none.yaml")}", error);
        Assert.False(File.Exists(_database.Path));
    }

    [Fact]
    public async Task Nobody_can_be_the_user_of_the_seed_files()
    {
        await SeedWorkflowAsync();
        await using var server = new WreqServer(_database);

        foreach (var address in new[] { "SEED FILES", "Seed files" })
        {
            Assert.Equal(1, (await _database.RunAsync(["set-password", address], Database.Password, Database.Password)).Code);
            Assert.Equal(1, (await _database.RunAsync(["activate-user", address])).Code);
            using var answer = await server.CreateClient().PostAsJsonAsync(
                "/v1/sign-in", new { email = address, password = Database.Password }, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode);
        }

        Assert.Equal(1, await CountAsync("Users WHERE Name = 'Seed files' AND IsActive = 0 AND PasswordHash = ''"));
    }

    // AC-96
    [Fact]
    public async Task Users_survive_when_the_database_is_made_again_from_the_examples()
    {
        await _database.AddUserAsync("ana@example.org", "Ana");
        await SeedWorkflowAsync();
        await _database.ExecuteAsync("ALTER TABLE Items ADD COLUMN Another INTEGER");
        var older = _database.PathOf("older.db");
        File.Move(_database.Path, older);

        var (copied, output, _) = await _database.RunAsync(["copy-users", older]);
        Assert.Equal(0, copied);
        Assert.Contains("1 user was copied", output);
        foreach (var example in new[] { "wreq", "wreq-ui" })
        {
            foreach (var (command, file) in new[] { ("seed-workflow", "workflow.yaml"), ("seed-data", "seed.yaml") })
            {
                var (code, _, error) = await _database.RunAsync([command, Path.Combine(Examples(), example, file)]);
                Assert.True(code == 0, error);
            }
        }

        await using var server = new WreqServer(_database);
        var ana = new ApiUser(server.ClientWith(await server.SignInAsync("ana@example.org")));
        Assert.Equal(["WREQ", "WREQUI"], (await ana.GetAsync("/v1/projects")).GetProperty("items").EnumerateArray().Select(p => p.GetProperty("key").GetString()));
        Assert.Equal(1, await CountAsync("Users WHERE Name = 'Seed files'"));
        Assert.Equal(0, await CountAsync("ItemFieldValues WHERE MarkdownValue LIKE '%' || char(10)"));
    }

    [Fact]
    public async Task Users_are_copied_before_anything_is_seeded()
    {
        await _database.AddUserAsync("ana@example.org", "Ana");
        var older = _database.PathOf("older.db");
        File.Move(_database.Path, older);
        await SeedWorkflowAsync();

        var (code, _, error) = await _database.RunAsync(["copy-users", older]);

        Assert.Equal(1, code);
        Assert.Contains("before anything is seeded", error);
    }

    public void Dispose() => _database.Dispose();

    private static string Examples([CallerFilePath] string path = "") =>
        Path.GetFullPath("../../../examples", Path.GetDirectoryName(path)!);

    private static async Task<List<JsonElement>> ListAsync(ApiUser user, string what) =>
        [.. (await user.GetAsync($"/v1/projects/SHOP/{what}")).GetProperty("items").EnumerateArray()];

    private Task<long> CountAsync(string from) => _database.ExecuteAsync($"SELECT COUNT(*) FROM {from}");

    private async Task SeedWorkflowAsync()
    {
        var (code, _, error) = await _database.RunAsync(["seed-workflow", Write("workflow.yaml", LinkTests.Workflow)]);
        Assert.True(code == 0, error);
    }

    /// <summary>The files are in a folder of their own, so that there is something outside of it.</summary>
    private string Write(string name, string text)
    {
        var path = _database.PathOf($"seed/{name}");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }
}
