using System.Net;
using System.Text.Json;

namespace Wreq.Integration.Tests.Items;

public sealed class ItemTests : IAsyncLifetime
{
    internal const string Workflow = """
        schemaVersion: 3
        name: test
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
              kind: { type: enum, values: [functional, non-functional, constraint] }
              estimate: { type: integer, min: 0 }
              text: { type: markdown }
          acceptanceCriterion:
            prefix: AC
            fields:
              title: { type: string, required: true }
              kind: { type: enum, values: [functional, other] }
              estimate: { type: string }
          testPlan:
            kind: document
            prefix: TP
            fields:
              title: { type: string, required: true }
              text: { type: markdown }
        """;

    private const string Items = "/v1/projects/SHOP/items";

    private readonly Database _database = new();
    private readonly WreqServer _server;
    private ApiUser _ana = null!;

    public ItemTests() => _server = new WreqServer(_database);

    public async ValueTask InitializeAsync()
    {
        _ana = await ApiUser.SignInAsync(_server, _database, "Ana");
        await _ana.UploadWorkflowAsync(Workflow);
        await _ana.PostAsync("/v1/projects", new { key = "SHOP", name = "Web shop", workflow = new { name = "test" } });
    }

    // The example of the requirement: AC-1, AC-45, AC-46, AC-77, AC-109, AC-110, AC-134, AC-135
    [Fact]
    public async Task What_was_approved_once_is_kept()
    {
        var ben = await ApiUser.SignInAsync(_server, _database, "Ben");
        var item = await CreateAsync("First words");
        item = await UpdateAsync(item, "Better words");
        Assert.Equal("1 draft", Describe(item));
        item = await SetStatusAsync(item, "in-review");
        Assert.Equal("item.notDraft", await CodeOfUpdateAsync(item, "Too early"));
        item = await SetStatusAsync(item, "draft");
        item = await UpdateAsync(item, "Good words");
        item = await SetStatusAsync(item, "approved");
        Assert.Equal("1 approved", Describe(item));
        Assert.Equal("item.notDraft", await CodeOfUpdateAsync(item, "Too late"));
        _server.Time.Advance(TimeSpan.FromDays(1));
        item = await SetStatusAsync(item, "draft", ben);
        Assert.Equal("2 draft", Describe(item));
        Assert.Equal(item.ToString(), (await _ana.GetAsync(Address(item))).ToString());
        Assert.Equal("Good words", await TitleOfVersionAsync(2));
        item = await UpdateAsync(item, "Changed words");
        Assert.Equal("2 draft", Describe(item));

        var versions = (await _ana.GetAsync($"{Address(item)}/versions")).GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(
            ["1 approved Ana", "2 draft Ben"],
            versions.Select(v => $"{v.GetProperty("version")} {v.GetProperty("status")} {v.GetProperty("createdBy").GetProperty("name")}"));
        Assert.Equal(new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc), versions[1].GetProperty("createdAtUtc").GetDateTime());
        Assert.Equal("Good words", await TitleOfVersionAsync(1));
        Assert.Equal("Changed words", await TitleOfVersionAsync(2));

        var history = (await _ana.GetAsync($"{Address(item)}/status-changes")).GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(
            ["1 draft in-review Ana", "1 in-review draft Ana", "1 draft approved Ana"],
            history.Select(c => $"{c.GetProperty("version")} {c.GetProperty("from")} {c.GetProperty("to")} "
                + c.GetProperty("changedBy").GetProperty("name")));

        async Task<string?> TitleOfVersionAsync(int version) =>
            (await _ana.GetAsync($"{Address(item)}/versions/{version}")).GetProperty("fields").GetProperty("title").GetString();

        async Task<string?> CodeOfUpdateAsync(JsonElement current, string title) => (await _ana.PutAsync(
            Address(current), new { revision = current.GetProperty("revision").GetInt32(), fields = new { title } }, HttpStatusCode.Conflict))
            .GetProperty("code").GetString();
    }

    // AC-44, AC-23, AC-92
    [Fact]
    public async Task What_a_change_answers_is_what_is_stored()
    {
        var ben = await ApiUser.SignInAsync(_server, _database, "Ben");
        var created = await _ana.PostAsync(Items, new
        {
            type = "REQ",
            path = "~/a//b/",
            fields = new { title = "One", kind = "functional", estimate = 5, text = "a\r\nb" },
        });
        Assert.Equal(created.ToString(), (await _ana.GetAsync(Address(created))).ToString());
        Assert.Equal("""{"title":"One","kind":"functional","estimate":5,"text":"a\nb"}""", JsonSerializer.Serialize(created.GetProperty("fields")));

        _server.Time.Advance(TimeSpan.FromHours(1));
        var updated = await ben.PutAsync(Address(created), new { revision = 1, fields = new { title = "Two", estimate = 6 } });
        Assert.Equal(updated.ToString(), (await _ana.GetAsync(Address(created))).ToString());
        Assert.Equal("""{"title":"Two","estimate":6}""", JsonSerializer.Serialize(updated.GetProperty("fields")));
        Assert.Equal("~/a/b", updated.GetProperty("path").GetString());
        Assert.Equal(created.GetProperty("createdAtUtc").ToString(), updated.GetProperty("createdAtUtc").ToString());
        Assert.Equal("Ana", updated.GetProperty("createdBy").GetProperty("name").GetString());
        Assert.Equal("Ben", updated.GetProperty("updatedBy").GetProperty("name").GetString());
        Assert.Equal(TimeSpan.FromHours(1), updated.GetProperty("updatedAtUtc").GetDateTime() - updated.GetProperty("createdAtUtc").GetDateTime());

        var approved = await SetStatusAsync(updated, "approved");
        Assert.Equal(approved.ToString(), (await _ana.GetAsync(Address(created))).ToString());
        var moved = await _ana.PutAsync(Address(created), new { revision = 3, path = "~/c", fields = new { title = "Two", estimate = 6 } });
        Assert.Equal(moved.ToString(), (await _ana.GetAsync(Address(created))).ToString());
        Assert.Equal(("1 approved", 4), (Describe(moved), moved.GetProperty("revision").GetInt32()));
    }

    // AC-31
    [Fact]
    public async Task Each_value_has_a_row_with_the_column_for_its_type()
    {
        await _ana.PostAsync(Items, new { type = "REQ", fields = new { title = "One", estimate = 5, text = "**Words**", kind = "" } });

        Assert.Equal(3, await CountAsync("ItemFieldValues"));
        Assert.Equal(1, await CountAsync("ItemFieldValues WHERE Field = 'title' AND TextValue = 'One' AND IntegerValue IS NULL AND MarkdownValue IS NULL"));
        Assert.Equal(1, await CountAsync("ItemFieldValues WHERE Field = 'estimate' AND IntegerValue = 5 AND TextValue IS NULL AND MarkdownValue IS NULL"));
        Assert.Equal(1, await CountAsync("ItemFieldValues WHERE Field = 'text' AND MarkdownValue = '**Words**' AND TextValue IS NULL AND IntegerValue IS NULL"));
        foreach (var change in new[] { "TextValue = 'x', IntegerValue = 1", "TextValue = NULL, IntegerValue = NULL" })
        {
            await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(
                () => _database.ExecuteAsync($"UPDATE ItemFieldValues SET {change} WHERE Field = 'title'"));
        }
    }

    // AC-106, AC-107
    [Fact]
    public async Task Numbers_are_counted_for_each_type_and_project()
    {
        await _ana.PostAsync("/v1/projects", new { key = "OTHER", name = "Other", workflow = new { name = "test" } });

        Assert.Equal("REQ-1", Number(await CreateAsync("a")));
        Assert.Equal("REQ-2", Number(await CreateAsync("b")));
        Assert.Equal("AC-1", Number(await CreateAsync("c", "AC")));
        Assert.Equal("REQ-1", Number(await _ana.PostAsync("/v1/projects/OTHER/items", new { type = "REQ", fields = new { title = "d" } })));
        Assert.Equal("REQ-3", Number(await CreateAsync("e")));
    }

    [Fact]
    public async Task Items_created_at_the_same_moment_have_different_numbers()
    {
        var items = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => CreateAsync($"Item {i}")));

        Assert.Equal(Enumerable.Range(1, 12).Select(i => $"REQ-{i}"), items.Select(Number).OrderBy(n => n!.Length).ThenBy(n => n));
    }

    // AC-4, AC-50
    [Fact]
    public async Task Only_one_of_many_changes_at_the_same_moment_is_stored()
    {
        var item = await CreateAsync("One");

        var changes = await Task.WhenAll(Enumerable.Range(0, 8).Select(async i =>
        {
            try
            {
                await UpdateAsync(item, $"Change {i}");
                return $"Change {i}";
            }
            catch (Xunit.Sdk.TrueException e) when (e.Message.StartsWith("Conflict"))
            {
                return null;
            }
        }));

        var stored = await _ana.GetAsync(Address(item));
        Assert.Equal(Assert.Single(changes, change => change is not null), stored.GetProperty("fields").GetProperty("title").GetString());
        Assert.Equal((2, "1 draft"), (stored.GetProperty("revision").GetInt32(), Describe(stored)));

        item = await SetStatusAsync(stored, "approved");
        var starts = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            try
            {
                return Describe(await SetStatusAsync(item, "draft"));
            }
            catch (Xunit.Sdk.TrueException e) when (e.Message.StartsWith("Conflict"))
            {
                return null;
            }
        }));
        Assert.Equal("2 draft", Assert.Single(starts, start => start is not null));
        Assert.Equal(2, await CountAsync("ItemVersions"));
    }

    // AC-51
    [Fact]
    public async Task A_status_based_on_an_older_text_is_not_stored()
    {
        var read = await CreateAsync("One");
        await UpdateAsync(read, "Two");

        var problem = await _ana.PutAsync($"{Address(read)}/status", new { revision = 1, status = "approved" }, HttpStatusCode.Conflict);

        Assert.Equal("item.staleRevision", problem.GetProperty("code").GetString());
        Assert.Equal("draft", (await _ana.GetAsync(Address(read))).GetProperty("status").GetString());
        Assert.Equal(0, await CountAsync("StatusChanges"));
    }

    [Fact]
    public async Task An_item_is_only_found_in_its_own_project()
    {
        await _ana.PostAsync("/v1/projects", new { key = "OTHER", name = "Other", workflow = new { name = "test" } });
        var item = await CreateAsync("One");

        await _ana.GetAsync(Address(item).Replace("SHOP", "OTHER"), HttpStatusCode.NotFound);
        Assert.Empty((await _ana.GetAsync("/v1/projects/OTHER/items")).GetProperty("items").EnumerateArray());
    }

    // AC-78, AC-79, AC-80
    [Fact]
    public async Task A_deleted_project_leaves_nothing_behind()
    {
        await _ana.PostAsync("/v1/projects", new { key = "OTHER", name = "Other", workflow = new { name = "test" } });
        await _ana.PostAsync("/v1/projects/OTHER/items", new { type = "REQ", fields = new { title = "Stays" } });
        var item = await SetStatusAsync(await CreateAsync("One"), "approved");
        await UpdateAsync(await SetStatusAsync(item, "draft"), "Two");

        await _ana.DeleteAsync("/v1/projects/SHOP");

        Assert.Equal(1, await CountAsync("Items"));
        Assert.Equal(1, await CountAsync("ItemVersions"));
        Assert.Equal(1, await CountAsync("ItemFieldValues"));
        Assert.Equal(0, await CountAsync("StatusChanges"));
        await _ana.PostAsync("/v1/projects", new { key = "SHOP", name = "Again", workflow = new { name = "test" } });
        Assert.Empty((await _ana.GetAsync(Items)).GetProperty("items").EnumerateArray());
        Assert.Equal("REQ-1", Number(await CreateAsync("New")));
    }

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        _database.Dispose();
    }

    private static string Address(JsonElement item) => $"{Items}/{item.GetProperty("id")}";

    private static string? Number(JsonElement item) => item.GetProperty("number").GetString();

    private static string Describe(JsonElement item) =>
        $"{item.GetProperty("version")} {item.GetProperty("status")}";

    private Task<long> CountAsync(string from) => _database.ExecuteAsync($"SELECT COUNT(*) FROM {from}");

    private Task<JsonElement> CreateAsync(string title, string type = "REQ") =>
        _ana.PostAsync(Items, new { type, fields = new { title } });

    private Task<JsonElement> UpdateAsync(JsonElement item, string title) =>
        _ana.PutAsync(Address(item), new { revision = item.GetProperty("revision").GetInt32(), fields = new { title } });

    private Task<JsonElement> SetStatusAsync(JsonElement item, string status, ApiUser? user = null) => (user ?? _ana).PutAsync(
        $"{Address(item)}/status", new { revision = item.GetProperty("revision").GetInt32(), status });
}
