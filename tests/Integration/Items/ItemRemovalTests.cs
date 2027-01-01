using System.Net;
using System.Text.Json;

namespace Wreq.Integration.Tests.Items;

public sealed class ItemRemovalTests : IAsyncLifetime
{
    private const string Workflow = """
        schemaVersion: 2
        name: removing
        itemTypes:
          requirement:
            prefix: REQ
            fields: { title: { type: string, required: true }, text: { type: markdown } }
            statuses: [draft, approved, obsolete]
            initialStatus: draft
            obsoleteStatuses: [obsolete]
          acceptanceCriterion:
            prefix: AC
            fields: { title: { type: string, required: true } }
            statuses: [draft, obsolete]
            initialStatus: draft
            obsoleteStatuses: [obsolete]
        linkTypes:
          verifies: { from: acceptanceCriterion, to: requirement, suspectOnChange: true, required: true }
          mentions: { from: acceptanceCriterion, to: requirement, suspectOnChange: false }
          derivesFrom: { from: requirement, to: requirement, suspectOnChange: true }
        """;

    private const string Items = "/v1/projects/SHOP/items";
    private const string Links = "/v1/projects/SHOP/links";

    private readonly Database _database = new();
    private readonly WreqServer _server;
    private ApiUser _ana = null!;

    public ItemRemovalTests() => _server = new WreqServer(_database);

    public async ValueTask InitializeAsync()
    {
        _ana = await ApiUser.SignInAsync(_server, _database, "Ana");
        await _ana.UploadWorkflowAsync(Workflow);
        await _ana.PostAsync("/v1/projects", new { key = "SHOP", name = "Web shop", workflow = new { name = "removing" } });
    }

    // AC-118, AC-120, AC-122
    [Fact]
    public async Task A_removed_item_is_gone_but_kept_in_the_database()
    {
        var (first, item, derived) = (await RequirementAsync("One"), await RequirementAsync("Two"), await RequirementAsync("Three"));
        item = await _ana.PutAsync(
            $"{Items}/{Id(await SetStatusAsync(item, "approved"))}", new { revision = 2, path = "~/old", fields = new { title = "Two again", text = "x" } });
        item = await SetStatusAsync(item, "obsolete");
        await LinkAsync(item, first);
        await LinkAsync(derived, item);
        await LinkAsync(derived, first);
        _server.Time.Advance(TimeSpan.FromHours(1));

        await _ana.DeleteAsync(Address(item));

        foreach (var part in new[] { "", "/versions", "/versions/1", "/status-changes" })
        {
            await _ana.GetAsync(AddressOf(item, part), HttpStatusCode.NotFound);
        }

        foreach (var query in new[] { "", "?q=REQ-2", "?q=again", "?path=~/old", "?status=obsolete" })
        {
            Assert.DoesNotContain("REQ-2", await NumbersAsync(query));
        }

        await _ana.PutAsync(Address(item), new { revision = 4, fields = new { title = "Back" } }, HttpStatusCode.NotFound);
        await _ana.PutAsync(AddressOf(item, "/status"), new { revision = 4, status = "draft" }, HttpStatusCode.NotFound);
        await _ana.DeleteAsync(Address(item), HttpStatusCode.NotFound);
        await _ana.PostAsync(Links, new { type = "derivesFrom", from = Id(first), to = Id(item) }, HttpStatusCode.BadRequest);
        await _ana.GetAsync($"{Links}?item={Id(item)}", HttpStatusCode.BadRequest);

        // The link that has nothing to do with it stays, and so do the items at the other ends.
        var link = Assert.Single((await _ana.GetAsync(Links)).GetProperty("items").EnumerateArray());
        Assert.Equal((Id(derived), Id(first)), (Id(link.GetProperty("from")), Id(link.GetProperty("to"))));
        foreach (var other in new[] { first, derived })
        {
            Assert.Equal(other.ToString(), (await _ana.GetAsync($"{Items}/{Id(other)}")).ToString());
        }

        var by = $"RemovedById = (SELECT Id FROM Users WHERE Name = 'Ana') AND RemovedAtUtc = CreatedAtUtc + {60 * 60 * 1000}";
        Assert.Equal(1, await CountAsync($"Items WHERE PublicId = '{Id(item).ToUpperInvariant()}' AND {by}"));
        Assert.Equal(2, await CountAsync($"Links WHERE {by}"));
        Assert.Equal(2, await CountAsync("ItemVersions JOIN Items i ON i.Id = ItemId WHERE i.RemovedAtUtc IS NOT NULL"));
        Assert.Equal(3, await CountAsync("ItemFieldValues JOIN Items i ON i.Id = ItemId WHERE i.RemovedAtUtc IS NOT NULL"));
        Assert.Equal(2, await CountAsync("StatusChanges JOIN Items i ON i.Id = ItemId WHERE i.RemovedAtUtc IS NOT NULL"));
    }

    // AC-122
    [Fact]
    public async Task The_number_of_a_removed_item_is_not_used_again()
    {
        await RequirementAsync("One");
        await _ana.DeleteAsync(Address(await SetStatusAsync(await RequirementAsync("Two"), "obsolete")));

        Assert.Equal("REQ-3", (await RequirementAsync("Three")).GetProperty("number").GetString());
    }

    // AC-119, AC-123
    [Fact]
    public async Task Only_an_obsolete_item_at_its_current_revision_is_removed()
    {
        var item = await SetStatusAsync(await RequirementAsync("One"), "approved");
        await RefusedAsync(item, "item.notObsolete");

        var obsolete = await SetStatusAsync(item, "obsolete");
        await RefusedAsync(item, "item.staleRevision");

        // Somebody needs it after all. Who still wants to remove it has to look at it again.
        var back = await SetStatusAsync(obsolete, "draft");
        await RefusedAsync(obsolete, "item.staleRevision");
        Assert.Equal(back.ToString(), (await _ana.GetAsync($"{Items}/{Id(item)}")).ToString());
    }

    // AC-121
    [Fact]
    public async Task An_item_stays_as_long_as_another_one_needs_it()
    {
        var (one, two) = (await RequirementAsync("One"), await RequirementAsync("Two"));
        await CriterionAsync("Both", one, two);
        var only = await CriterionAsync("Only one", one);
        await LinkAsync(two, one);
        await LinkAsync(only, two, "mentions");
        one = await SetStatusAsync(one, "obsolete");

        var problem = await RefusedAsync(one, "item.needed");

        Assert.Contains("because AC-2 needs its link", problem);
        Assert.Equal(5, await CountAsync("Links WHERE RemovedAtUtc IS NULL"));
        Assert.Equal(one.ToString(), (await _ana.GetAsync($"{Items}/{Id(one)}")).ToString());

        await _ana.DeleteAsync(Address(await SetStatusAsync(only, "obsolete")));
        await _ana.DeleteAsync(Address(one));
        Assert.Equal(["AC-1", "REQ-2"], await NumbersAsync(""));
        Assert.Equal(1, await CountAsync("Links WHERE RemovedAtUtc IS NULL"));
    }

    // AC-121
    [Fact]
    public async Task A_criterion_keeps_a_requirement_also_when_all_are_removed_at_the_same_moment()
    {
        var requirements = new List<JsonElement>();
        foreach (var title in new[] { "One", "Two", "Three" })
        {
            requirements.Add(await SetStatusAsync(await RequirementAsync(title), "obsolete"));
        }

        await CriterionAsync("Checks", [.. requirements]);

        var removed = await Task.WhenAll(requirements.Select(async requirement =>
        {
            try
            {
                await _ana.DeleteAsync(Address(requirement));
                return true;
            }
            catch (Xunit.Sdk.TrueException e) when (e.Message.StartsWith("Conflict") && e.Message.Contains("item.needed"))
            {
                return false;
            }
        }));

        Assert.Equal(2, removed.Count(isRemoved => isRemoved));
        Assert.Equal(1, await CountAsync("Links WHERE RemovedAtUtc IS NULL"));
    }

    // AC-118: an export does not have it, and its number could not be stored a second time
    [Fact]
    public async Task A_project_with_a_removed_item_is_exported_without_it_and_cannot_be_filled()
    {
        await _ana.DeleteAsync(Address(await SetStatusAsync(await RequirementAsync("One"), "obsolete")));
        var folder = _database.PathOf("export");

        var (code, output, error) = await _database.RunAsync(["export-project", "SHOP", folder]);
        Assert.True(code == 0, error);
        Assert.Contains("with 0 items and 0 links", output);

        var seed = System.IO.Path.Combine(folder, "other.yaml");
        await File.WriteAllTextAsync(
            seed,
            """
            project: { key: SHOP, name: Web shop, workflow: { name: removing } }
            items:
              - { id: REQ-1, type: requirement, title: Again }
            """,
            TestContext.Current.CancellationToken);
        (code, _, error) = await _database.RunAsync(["seed-data", seed]);
        Assert.Equal(1, code);
        Assert.Contains("already has items, or had some", error);
    }

    // A rule that no request can break as long as the code is right
    [Fact]
    public async Task The_database_refuses_a_removal_without_a_user()
    {
        await RequirementAsync("One");

        await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(() => _database.ExecuteAsync("UPDATE Items SET RemovedAtUtc = 1"));
    }

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        _database.Dispose();
    }

    private static string Id(JsonElement json) => json.GetProperty("id").GetString()!;

    private static string Address(JsonElement item) => $"{Items}/{Id(item)}?revision={item.GetProperty("revision")}";

    private static string AddressOf(JsonElement item, string part) => $"{Items}/{Id(item)}{part}";

    private Task<long> CountAsync(string from) => _database.ExecuteAsync($"SELECT COUNT(*) FROM {from}");

    private async Task<List<string?>> NumbersAsync(string query) =>
        [.. (await _ana.GetAsync(Items + query)).GetProperty("items").EnumerateArray().Select(item => item.GetProperty("number").GetString())];

    private async Task<string> RefusedAsync(JsonElement item, string code)
    {
        var problem = await _ana.DeleteAsync(Address(item), HttpStatusCode.Conflict);
        Assert.Equal(code, problem.GetProperty("code").GetString());
        return problem.GetProperty("detail").GetString()!;
    }

    private Task<JsonElement> LinkAsync(JsonElement from, JsonElement to, string type = "derivesFrom") =>
        _ana.PostAsync(Links, new { type, from = Id(from), to = Id(to) });

    private Task<JsonElement> RequirementAsync(string title) => _ana.PostAsync(Items, new { type = "REQ", fields = new { title } });

    private Task<JsonElement> CriterionAsync(string title, params JsonElement[] requirements) =>
        _ana.PostAsync(Items, new { type = "AC", fields = new { title }, links = new { verifies = requirements.Select(Id) } });

    private Task<JsonElement> SetStatusAsync(JsonElement item, string status) => _ana.PutAsync(
        $"{Items}/{Id(item)}/status", new { revision = item.GetProperty("revision").GetInt32(), status });
}
