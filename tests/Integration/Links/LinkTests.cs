using System.Net;
using System.Text.Json;

namespace Wreq.Integration.Tests.Links;

public sealed class LinkTests : IAsyncLifetime
{
    internal const string Workflow = """
        schemaVersion: 3
        name: linked
        roles: { author: { can: [create, edit, link, review-links, remove] } }
        flow:
          draft: { in-review: [author], approved: [author], obsolete: [author] }
          in-review: { draft: [author] }
          approved: { draft: [author], obsolete: [author] }
        itemTypes:
          requirement:
            prefix: REQ
            fields: { title: { type: string, required: true } }
          acceptanceCriterion:
            prefix: AC
            fields: { title: { type: string, required: true } }
        linkTypes:
          verifies: { from: acceptanceCriterion, to: requirement, suspectOnChange: true, required: true }
          derivesFrom: { from: requirement, to: requirement, suspectOnChange: true }
          mentions: { from: requirement, to: requirement }
        """;

    private const string Items = "/v1/projects/SHOP/items";
    private const string Links = "/v1/projects/SHOP/links";

    private readonly Database _database = new();
    private readonly WreqServer _server;
    private ApiUser _ana = null!;

    public LinkTests() => _server = new WreqServer(_database);

    public async ValueTask InitializeAsync()
    {
        _ana = await ApiUser.SignInAsync(_server, _database, "Ana");
        await _ana.UploadWorkflowAsync(Workflow);
        await _ana.PostAsync("/v1/projects", new { key = "SHOP", name = "Web shop", workflow = new { name = "linked" } });
    }

    // The example of the requirement: AC-2, AC-3, AC-56, AC-57, AC-58, AC-71
    [Fact]
    public async Task A_link_is_suspect_from_a_new_version_of_its_target_until_it_is_reviewed()
    {
        var ben = await ApiUser.SignInAsync(_server, _database, "Ben");
        var requirement = await RequirementAsync("First words");
        var criterion = await CriterionAsync("Checks it", requirement);
        await _ana.PostAsync(Links, new { type = "mentions", from = Id(await RequirementAsync("Other")), to = Id(requirement) });
        var link = Assert.Single(await ListAsync("?type=verifies"));
        Assert.Equal("1 of 1 False", Describe(link));

        requirement = await UpdateAsync(requirement, "Better words");
        Assert.Equal("1 of 1 False", Describe(await ReadAsync(link)));
        requirement = await SetStatusAsync(await SetStatusAsync(requirement, "approved"), "draft");
        Assert.Equal("1 of 2 True", Describe(await ReadAsync(link)));
        Assert.Equal([Id(link)], (await ListAsync("?suspect=true")).Select(Id));
        Assert.Single(await ListAsync("?suspect=false"));

        Assert.Equal("link.targetNotReady", await ReviewAsync(link, 2, HttpStatusCode.Conflict));
        requirement = await SetStatusAsync(await UpdateAsync(requirement, "Changed words"), "in-review");
        Assert.Equal("link.targetNotReady", await ReviewAsync(link, 2, HttpStatusCode.Conflict));
        requirement = await SetStatusAsync(await SetStatusAsync(requirement, "draft"), "approved");
        Assert.Equal("link.staleReview", await ReviewAsync(link, 1, HttpStatusCode.Conflict));
        Assert.Equal("1 of 2 True", Describe(await ReadAsync(link)));

        _server.Time.Advance(TimeSpan.FromDays(1));
        var reviewed = await ben.PutAsync($"{Links}/{Id(link)}/review", new { version = 2 });
        Assert.Equal("2 of 2 False", Describe(reviewed));
        Assert.Equal(reviewed.ToString(), (await ReadAsync(link)).ToString());
        Assert.Equal("Ana", reviewed.GetProperty("createdBy").GetProperty("name").GetString());
        Assert.Equal("Ben", reviewed.GetProperty("reviewedBy").GetProperty("name").GetString());
        Assert.Equal(TimeSpan.FromDays(1), reviewed.GetProperty("reviewedAtUtc").GetDateTime() - reviewed.GetProperty("createdAtUtc").GetDateTime());
        Assert.Empty(await ListAsync("?suspect=true"));

        // The item that the link starts at does not matter.
        criterion = await SetStatusAsync(await SetStatusAsync(criterion, "approved"), "draft");
        await SetStatusAsync(criterion, "approved");
        Assert.Equal("2 of 2 False", Describe(await ReadAsync(link)));
    }

    // AC-32, AC-24
    [Fact]
    public async Task What_creating_a_link_answers_is_what_is_stored()
    {
        var (one, two) = (await RequirementAsync("One"), await RequirementAsync("Two"));

        var link = await _ana.PostAsync(Links, new { type = "derivesFrom", from = Id(one), to = Id(two) });

        Assert.Equal(link.ToString(), (await ReadAsync(link)).ToString());
        Assert.Equal(link.ToString(), Assert.Single(await ListAsync()).ToString());
        Assert.Equal(("REQ-1", "REQ-2"), (link.GetProperty("from").GetProperty("number").GetString(), link.GetProperty("to").GetProperty("number").GetString()));
        Assert.Equal((Id(one), Id(two)), (Id(link.GetProperty("from")), Id(link.GetProperty("to"))));
    }

    // AC-34
    [Fact]
    public async Task Of_many_equal_links_at_the_same_moment_one_is_stored()
    {
        var (one, two) = (await RequirementAsync("One"), await RequirementAsync("Two"));

        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            try
            {
                await _ana.PostAsync(Links, new { type = "derivesFrom", from = Id(one), to = Id(two) });
                return true;
            }
            catch (Xunit.Sdk.TrueException e) when (e.Message.StartsWith("Conflict") && e.Message.Contains("link.exists"))
            {
                return false;
            }
        }));

        Assert.Single(answers, isStored => isStored);
        Assert.Single(await ListAsync());

        // Another type or the opposite direction is another link.
        await _ana.PostAsync(Links, new { type = "mentions", from = Id(one), to = Id(two) });
        await _ana.PostAsync(Links, new { type = "derivesFrom", from = Id(two), to = Id(one) });
        Assert.Equal(3, (await ListAsync()).Count);
    }

    // AC-35, AC-69
    [Fact]
    public async Task Links_are_found_by_item_and_type()
    {
        var (one, two, three) = (await RequirementAsync("One"), await RequirementAsync("Two"), await RequirementAsync("Three"));
        var criterion = await CriterionAsync("Checks", two);
        var into = await _ana.PostAsync(Links, new { type = "derivesFrom", from = Id(one), to = Id(two) });
        var outOf = await _ana.PostAsync(Links, new { type = "mentions", from = Id(two), to = Id(three) });
        await _ana.PostAsync(Links, new { type = "mentions", from = Id(one), to = Id(three) });

        var ofTwo = await ListAsync($"?item={Id(two)}");
        Assert.Equal(3, ofTwo.Count);
        Assert.Equal([Id(into), Id(outOf)], ofTwo.Skip(1).Select(Id));
        Assert.Equal(2, (await ListAsync("?type=mentions")).Count);
        Assert.Equal([Id(outOf)], (await ListAsync($"?type=mentions&item={Id(two)}")).Select(Id));
        Assert.Equal(Id(ofTwo[0]), Id(Assert.Single(await ListAsync($"?item={Id(criterion)}"))));

        await _ana.PostAsync("/v1/projects", new { key = "OTHER", name = "Other", workflow = new { name = "linked" } });
        Assert.Empty((await _ana.GetAsync("/v1/projects/OTHER/links")).GetProperty("items").EnumerateArray());
        await _ana.GetAsync($"/v1/projects/OTHER/links?item={Id(two)}", HttpStatusCode.BadRequest);
        await _ana.GetAsync($"/v1/projects/OTHER/links/{Id(into)}", HttpStatusCode.NotFound);
    }

    // AC-36, AC-37
    [Fact]
    public async Task A_removed_link_is_kept_and_can_be_made_again()
    {
        var (one, two) = (await RequirementAsync("One"), await RequirementAsync("Two"));
        var link = await _ana.PostAsync(Links, new { type = "derivesFrom", from = Id(one), to = Id(two) });
        _server.Time.Advance(TimeSpan.FromHours(1));

        await _ana.DeleteAsync($"{Links}/{Id(link)}");

        await _ana.GetAsync($"{Links}/{Id(link)}", HttpStatusCode.NotFound);
        await _ana.PutAsync($"{Links}/{Id(link)}/review", new { version = 1 }, HttpStatusCode.NotFound);
        Assert.Empty(await ListAsync());
        Assert.Empty(await ListAsync($"?item={Id(one)}"));
        var ana = await _database.ExecuteAsync("SELECT Id FROM Users WHERE Name = 'Ana'");
        Assert.Equal(1, await CountAsync($"Links WHERE RemovedById = {ana} AND RemovedAtUtc = CreatedAtUtc + 3600000"));
        Assert.Equal(one.ToString(), (await _ana.GetAsync($"{Items}/{Id(one)}")).ToString());

        var again = await _ana.PostAsync(Links, new { type = "derivesFrom", from = Id(one), to = Id(two) });
        Assert.NotEqual(Id(link), Id(again));
        await _ana.DeleteAsync($"{Links}/{Id(again)}");
        Assert.Equal(2, await CountAsync("Links"));
    }

    // AC-54
    [Fact]
    public async Task The_last_required_link_stays_also_when_all_are_removed_at_the_same_moment()
    {
        var criterion = await CriterionAsync("Checks", await RequirementAsync("One"), await RequirementAsync("Two"), await RequirementAsync("Three"));
        var links = await ListAsync($"?item={Id(criterion)}");
        Assert.Equal(3, links.Count);

        var removed = await Task.WhenAll(links.Select(async link =>
        {
            try
            {
                await _ana.DeleteAsync($"{Links}/{Id(link)}");
                return true;
            }
            catch (Xunit.Sdk.TrueException e) when (e.Message.StartsWith("Conflict") && e.Message.Contains("link.required"))
            {
                return false;
            }
        }));

        Assert.Equal(2, removed.Count(isRemoved => isRemoved));
        Assert.Single(await ListAsync());
    }

    // AC-52, AC-53, AC-70
    [Fact]
    public async Task An_item_is_stored_together_with_its_links_or_not_at_all()
    {
        var (one, two) = (await RequirementAsync("One"), await RequirementAsync("Two"));

        await RefusedAsync("links.verifies", new { });
        await RefusedAsync("links.verifies[1]", new { verifies = new[] { Id(one), Guid.NewGuid().ToString() } });
        Assert.Equal((2, 0), (await CountAsync("Items"), await CountAsync("Links")));

        var criterion = await CriterionAsync("Checks", one, two);
        Assert.Equal("AC-1", criterion.GetProperty("number").GetString());
        await RefusedAsync("links.verifies[0]", new { verifies = new[] { Id(criterion) } });
        var links = await ListAsync($"?item={Id(criterion)}");
        Assert.Equal([Id(one), Id(two)], links.Select(link => Id(link.GetProperty("to"))));
        Assert.All(links, link => Assert.Equal(Id(criterion), Id(link.GetProperty("from"))));
        Assert.Equal((3, 2), (await CountAsync("Items"), await CountAsync("Links")));

        async Task RefusedAsync(string place, object links)
        {
            var problem = await _ana.PostAsync(
                Items, new { type = "AC", fields = new { title = "Checks" }, links }, HttpStatusCode.BadRequest);
            Assert.Equal([place], problem.GetProperty("errors").EnumerateObject().Select(error => error.Name));
        }
    }

    // More targets than a statement of SQLite can have parameters
    [Fact]
    public async Task Any_number_of_links_can_be_given()
    {
        var one = await RequirementAsync("One");
        var targets = Enumerable.Range(0, 40_000).Select(_ => Guid.NewGuid().ToString()).Prepend(Id(one));

        var problem = await _ana.PostAsync(
            Items, new { type = "AC", fields = new { title = "Checks" }, links = new { verifies = targets } }, HttpStatusCode.BadRequest);

        Assert.Equal(40_000, problem.GetProperty("errors").EnumerateObject().Count());
    }

    // AC-78
    [Fact]
    public async Task A_deleted_project_takes_its_links_with_it()
    {
        await _ana.PostAsync("/v1/projects", new { key = "OTHER", name = "Other", workflow = new { name = "linked" } });
        var others = new List<string>();
        foreach (var title in new[] { "One", "Two" })
        {
            others.Add(Id(await _ana.PostAsync("/v1/projects/OTHER/items", new { type = "REQ", fields = new { title } })));
        }

        await _ana.PostAsync("/v1/projects/OTHER/links", new { type = "mentions", from = others[0], to = others[1] });
        var (one, two) = (await RequirementAsync("One"), await RequirementAsync("Two"));
        await CriterionAsync("Checks", one, two);
        var removed = await _ana.PostAsync(Links, new { type = "mentions", from = Id(one), to = Id(two) });
        await _ana.DeleteAsync($"{Links}/{Id(removed)}");
        Assert.Equal(4, await CountAsync("Links"));

        await _ana.DeleteAsync("/v1/projects/SHOP");

        Assert.Equal((2, 1), (await CountAsync("Items"), await CountAsync("Links")));
    }

    // AC-34, and rules that no request can break as long as the code is right
    [Theory]
    [InlineData("Type = 'derivesFrom'")]
    [InlineData("ToItemId = FromItemId")]
    [InlineData("ReviewedAtUtc = 1")]
    [InlineData("RemovedAtUtc = 1")]
    public async Task The_database_refuses_links_that_cannot_be_right(string change)
    {
        var (one, two) = (await RequirementAsync("One"), await RequirementAsync("Two"));
        await _ana.PostAsync(Links, new { type = "derivesFrom", from = Id(one), to = Id(two) });
        await _ana.PostAsync(Links, new { type = "mentions", from = Id(one), to = Id(two) });

        await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(
            () => _database.ExecuteAsync($"UPDATE Links SET {change} WHERE Type = 'mentions'"));
    }

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        _database.Dispose();
    }

    private static string Id(JsonElement json) => json.GetProperty("id").GetString()!;

    private static string Describe(JsonElement link) =>
        $"{link.GetProperty("reviewedVersion")} of {link.GetProperty("to").GetProperty("version")} {link.GetProperty("suspect")}";

    private Task<long> CountAsync(string from) => _database.ExecuteAsync($"SELECT COUNT(*) FROM {from}");

    private async Task<List<JsonElement>> ListAsync(string query = "") =>
        [.. (await _ana.GetAsync(Links + query)).GetProperty("items").EnumerateArray()];

    private Task<JsonElement> ReadAsync(JsonElement link) => _ana.GetAsync($"{Links}/{Id(link)}");

    private async Task<string?> ReviewAsync(JsonElement link, int version, HttpStatusCode expected) =>
        (await _ana.PutAsync($"{Links}/{Id(link)}/review", new { version }, expected)).GetProperty("code").GetString();

    private Task<JsonElement> RequirementAsync(string title) => _ana.PostAsync(Items, new { type = "REQ", fields = new { title } });

    private Task<JsonElement> CriterionAsync(string title, params JsonElement[] requirements) =>
        _ana.PostAsync(Items, new { type = "AC", fields = new { title }, links = new { verifies = requirements.Select(Id) } });

    private Task<JsonElement> UpdateAsync(JsonElement item, string title) => _ana.PutAsync(
        $"{Items}/{Id(item)}", new { revision = item.GetProperty("revision").GetInt32(), fields = new { title } });

    private Task<JsonElement> SetStatusAsync(JsonElement item, string status) => _ana.PutAsync(
        $"{Items}/{Id(item)}/status", new { revision = item.GetProperty("revision").GetInt32(), status });
}
