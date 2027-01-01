using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Wreq.Integration.Tests.Seeding;

public sealed class ExportCommandTests : IDisposable
{
    private const string Workflow = """
        # The comments of the workflow stay.
        schemaVersion: 3
        name: exported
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
              size: { type: enum, values: ["1: small", "2: large"] }
              estimate: { type: integer }
              text: { type: markdown, required: true }
              rationale: { type: markdown }
          acceptanceCriterion:
            prefix: AC
            fields: { title: { type: string, required: true }, then: { type: markdown } }
        linkTypes:
          verifies: { from: acceptanceCriterion, to: requirement, suspectOnChange: true, required: true }
          derivesFrom: { from: requirement, to: requirement, suspectOnChange: true }
        """;

    private readonly Database _database = new();
    private readonly Database _other = new();

    // AC-112
    [Fact]
    public async Task An_exported_project_can_be_seeded_into_a_new_database()
    {
        var before = await MakeProjectAsync();
        var folder = _database.PathOf("export");

        var (code, output, error) = await _database.RunAsync(["export-project", "SHOP", folder]);

        Assert.True(code == 0, error);
        Assert.Contains($"The project SHOP was exported to {folder}, with 6 items and 3 links. Files written: 4.", output);
        Assert.Contains("which links are in doubt. Here there are 1,", output);

        // The text of REQ-3 ends in a way that a file cannot have, so it is in the seed file.
        Assert.Equal(["requirements/REQ-1.md", "requirements/REQ-2.md", "seed.yaml", "workflow.yaml"], FilesIn(folder).Keys);
        Assert.Equal(Workflow, File.ReadAllText(Path.Combine(folder, "workflow.yaml")));
        await SeedAsync(_other, folder);
        await using var server = new WreqServer(_other);
        Assert.Equal(before, await DescribeAsync(await ApiUser.SignInAsync(server, _other, "Ben")));
    }

    // AC-113
    [Fact]
    public async Task The_same_project_gives_the_same_files()
    {
        await MakeProjectAsync();
        var (first, second, third) = (_database.PathOf("first"), _database.PathOf("second"), _database.PathOf("third"));
        await ExportAsync(_database, first);
        var files = FilesIn(first);

        Assert.Contains("The files there were already the same.", await ExportAsync(_database, first));
        Assert.Equal(files, FilesIn(first));
        await ExportAsync(_database, second);
        Assert.Equal(files, FilesIn(second));

        // Also from the database that was made of them.
        await SeedAsync(_other, first);
        await ExportAsync(_other, third);
        Assert.Equal(files, FilesIn(third));
    }

    [Fact]
    public async Task A_change_only_writes_what_belongs_to_it()
    {
        await MakeProjectAsync();
        var folder = _database.PathOf("export");
        await ExportAsync(_database, folder);
        await using var server = new WreqServer(_database);
        var ana = new ApiUser(server.ClientWith(await server.SignInAsync("Ana@example.org")));
        var item = (await ana.GetAsync("/v1/projects/SHOP/items?q=REQ-1")).GetProperty("items")[0];
        await ana.PutAsync($"/v1/projects/SHOP/items/{item.GetProperty("id")}", new { revision = item.GetProperty("revision").GetInt32(), fields = new { title = "Cancel", text = "New" } });

        Assert.Contains("Files written: 2.", await ExportAsync(_database, folder));
        Assert.Equal("New\n", File.ReadAllText(Path.Combine(folder, "requirements/REQ-1.md")));
    }

    [Theory]
    [InlineData("wreq", "WREQ")]
    [InlineData("wreq-ui", "WREQUI")]
    public async Task The_examples_can_be_exported_to_where_they_are(string example, string project)
    {
        var folder = _database.PathOf("example");
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Examples(), example), "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(folder, Path.GetRelativePath(Path.Combine(Examples(), example), file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }

        var before = FilesIn(folder);
        await SeedAsync(_database, folder);
        await ExportAsync(_database, folder, project);

        var after = FilesIn(folder);
        Assert.Equal(before.Remove("seed.yaml"), after.Remove("seed.yaml"));
        Assert.StartsWith(before["seed.yaml"][..before["seed.yaml"].IndexOf("project:", StringComparison.Ordinal)], after["seed.yaml"]);
        await SeedAsync(_other, folder);
    }

    [Fact]
    public async Task A_folder_with_other_files_stays_as_it_is()
    {
        await MakeProjectAsync();
        var folder = Directory.CreateDirectory(_database.PathOf("export")).FullName;
        File.WriteAllText(Path.Combine(folder, "workflow.yaml"), "Mine");

        var (code, _, error) = await _database.RunAsync(["export-project", "SHOP", folder]);

        Assert.Equal(1, code);
        Assert.Contains("Nothing was written.", error);
        Assert.Equal(["workflow.yaml"], FilesIn(folder).Keys);
        Assert.Equal("Mine", FilesIn(folder)["workflow.yaml"]);
    }

    [Fact]
    public async Task Without_a_database_none_is_made()
    {
        var (code, _, error) = await _database.RunAsync(["export-project", "SHOP", _database.PathOf("export")]);

        Assert.Equal(2, code);
        Assert.Contains($"There is no database {_database.Path}.", error);
        Assert.False(File.Exists(_database.Path));
        Assert.False(Directory.Exists(_database.PathOf("export")));
    }

    public void Dispose()
    {
        _database.Dispose();
        _other.Dispose();
    }

    private static string Examples([CallerFilePath] string path = "") =>
        Path.GetFullPath("../../../examples", Path.GetDirectoryName(path)!);

    private static ImmutableSortedDictionary<string, string> FilesIn(string folder) =>
        ImmutableSortedDictionary.CreateRange(
            StringComparer.Ordinal,
            Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(
                file => KeyValuePair.Create(Path.GetRelativePath(folder, file).Replace('\\', '/'), File.ReadAllText(file))));

    private static async Task<string> ExportAsync(Database database, string folder, string project = "SHOP")
    {
        var (code, output, error) = await database.RunAsync(["export-project", project, folder]);
        Assert.True(code == 0, error);
        return output;
    }

    private static async Task SeedAsync(Database database, string folder)
    {
        foreach (var (command, file) in new[] { ("seed-workflow", "workflow.yaml"), ("seed-data", "seed.yaml") })
        {
            var (code, _, error) = await database.RunAsync([command, Path.Combine(folder, file)]);
            Assert.True(code == 0, error);
        }
    }

    /// <summary>Everything that has to be the same afterwards, in the order in which it was made.</summary>
    private static async Task<List<string>> DescribeAsync(ApiUser user)
    {
        var project = await user.GetAsync("/v1/projects/SHOP");
        var items = await user.GetAsync("/v1/projects/SHOP/items");
        var links = await user.GetAsync("/v1/projects/SHOP/links");
        return
        [
            $"{project.GetProperty("name")} {project.GetProperty("workflow").GetProperty("name")}",
            .. items.GetProperty("items").EnumerateArray().Select(
                i => $"{i.GetProperty("number")} {i.GetProperty("type")} {i.GetProperty("status")} {i.GetProperty("path")} {i.GetProperty("fields")}"),
            .. links.GetProperty("items").EnumerateArray().Select(
                l => $"{l.GetProperty("type")} {l.GetProperty("from").GetProperty("number")} {l.GetProperty("to").GetProperty("number")}"),
        ];
    }

    private async Task<List<string>> MakeProjectAsync()
    {
        await using var server = new WreqServer(_database);
        var ana = await ApiUser.SignInAsync(server, _database, "Ana");

        // The project has the second version, which will be the first one in a new database.
        await ana.UploadWorkflowAsync(Workflow.Replace("2: large", "2: big"));
        await ana.UploadWorkflowAsync(Workflow);
        await ana.PostAsync("/v1/projects", new { key = "SHOP", name = "Shop: \"new\"", workflow = new { name = "exported" } });

        var cancel = await AddAsync("REQ", new { title = "Cancel: an order", size = "2: large", estimate = -5, text = "One\n\n- Two\n  - Three", rationale = "Why\n\n  not?" }, "~/orders");
        await AddAsync("AC", new { title = "Cancelled", then = "~" }, "~/orders", new { verifies = new[] { Id(cancel) } });
        var other = await AddAsync("REQ", new { title = "null", text = "# Heading\r\n\r\n```\n  code\n```" });
        var ends = await AddAsync("REQ", new { title = "🐈 'quoted' \\n", text = "Two empty lines follow, which a file cannot have.\n\n" }, "~/orders/new");
        await AddAsync("AC", new { title = "- [ ] {later}" }, links: new { verifies = new[] { Id(cancel) } }, status: "approved");
        await ana.PostAsync("/v1/projects/SHOP/links", new { type = "derivesFrom", from = Id(other), to = Id(cancel) });
        var links = (await ana.GetAsync("/v1/projects/SHOP/links?type=derivesFrom")).GetProperty("items");
        await ana.DeleteAsync($"/v1/projects/SHOP/links/{Id(links[0])}");

        // One is approved, one was approved and has a new version since then, and that puts its links in doubt.
        await SetStatusAsync(ends, "in-review");
        await SetStatusAsync(other, "approved");
        other = (await ana.GetAsync("/v1/projects/SHOP/items?q=REQ-2")).GetProperty("items")[0];
        await ana.PostAsync("/v1/projects/SHOP/items", new { type = "AC", fields = new { title = "Checks other" }, links = new { verifies = new[] { Id(other) } } });
        other = await SetStatusAsync(other, "draft");
        await ana.PutAsync($"/v1/projects/SHOP/items/{Id(other)}", new { revision = Revision(other), fields = new { title = "null", text = "# Heading\n\nChanged" } });
        return await DescribeAsync(ana);

        async Task<JsonElement> AddAsync(string type, object fields, string path = "~", object? links = null, string? status = null)
        {
            var item = await ana.PostAsync("/v1/projects/SHOP/items", new { type, path, fields, links });
            return status is null ? item : await SetStatusAsync(item, status);
        }

        Task<JsonElement> SetStatusAsync(JsonElement item, string status) =>
            ana.PutAsync($"/v1/projects/SHOP/items/{Id(item)}/status", new { revision = Revision(item), status });
    }

    private static string Id(JsonElement item) => item.GetProperty("id").GetString()!;

    private static int Revision(JsonElement item) => item.GetProperty("revision").GetInt32();
}
