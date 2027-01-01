using System.Net;
using System.Text;
using System.Text.Json;
using NSubstitute;
using Wreq.Core;
using Wreq.Core.Items;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Api.Tests;

public sealed class ItemEndpointsTests : IClassFixture<ApiHost>
{
    private const string Items = "/v1/projects/SHOP/items";

    private readonly ApiHost _api;
    private readonly TypedItem _item;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ItemEndpointsTests(ApiHost api)
    {
        _api = api;
        _api.Items.ClearReceivedCalls();
        var ana = UserRef.To(api.Ana.User);
        var now = new DateTime(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        _item = new TypedItem(
            new Item(
                4711,
                Guid.NewGuid(),
                "requirement",
                42,
                "~/functional",
                3,
                new ItemVersion(2, "draft", IsOpen: true, now, ana),
                new Dictionary<string, FieldValue>
                {
                    ["estimate"] = new IntegerValue(5),
                    ["text"] = new MarkdownValue("**Words**"),
                    ["title"] = new TextValue("Search"),
                },
                now,
                ana,
                now,
                ana),
            new ItemType(
                "requirement",
                ItemKind.Item,
                "REQ",
                [
                    new Field("title", FieldType.String, true, [], null, null),
                    new Field("estimate", FieldType.Integer, false, [], null, null),
                    new Field("rationale", FieldType.Markdown, false, [], null, null),
                    new Field("text", FieldType.Markdown, false, [], null, null),
                ],
                ["draft"],
                "draft",
                []));
    }

    // AC-24, AC-92
    [Fact]
    public async Task An_item_is_answered_with_its_number_and_without_ids_of_the_database()
    {
        _api.Items.GetAsync("SHOP", "some-id", Arg.Any<CancellationToken>()).Returns(_item);

        var json = await (await _api.Client("agent").GetAsync($"{Items}/some-id", Ct)).ReadAsync(HttpStatusCode.OK);

        Assert.Equal(
            [
                "id", "number", "type", "path", "version", "versionOpen", "status", "revision", "fields",
                "createdAtUtc", "createdBy", "updatedAtUtc", "updatedBy",
            ],
            json.Names());
        Assert.Equal(_item.Item.PublicId, json.GetProperty("id").GetGuid());
        Assert.Equal("REQ-42", json.GetProperty("number").GetString());
        Assert.Equal("""{"title":"Search","estimate":5,"text":"**Words**"}""", JsonSerializer.Serialize(json.GetProperty("fields")));
        Assert.Equal(["id", "name"], json.GetProperty("createdBy").Names());
        Assert.DoesNotContain("4711", json.ToString());
    }

    // AC-21
    [Fact]
    public async Task An_item_is_created_with_the_values_of_the_request()
    {
        _api.Items.CreateAsync(default!, default, default!, default, default!, default).ReturnsForAnyArgs(_item);

        var answer = await SendAsync(HttpMethod.Post, Items, """
            { "type": "REQ", "path": "~/a", "fields": { "title": "x", "estimate": 5, "none": null, "half": 1.5, "flag": true }, "links": { "verifies": ["a", null] } }
            """);

        await answer.ReadAsync(HttpStatusCode.Created);
        Assert.Equal($"{Items}/{_item.Item.PublicId}", answer.Headers.Location?.ToString());
        await _api.Items.Received(1).CreateAsync(
            "SHOP",
            "REQ",
            Arg.Is<ItemContent>(c => c.Path == "~/a"
                && (string?)c.Fields!["title"] == "x"
                && (long?)c.Fields["estimate"] == 5
                && c.Fields["none"] == null
                && c.Fields["half"] is JsonElement
                && c.Fields["flag"] is JsonElement),
            Arg.Is<IReadOnlyDictionary<string, IReadOnlyList<string?>?>?>(links => links!["verifies"]!.SequenceEqual(new[] { "a", null })),
            _api.Ana.User,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task What_is_missing_in_a_request_is_left_to_the_service()
    {
        _api.Items.CreateAsync(default!, default, default!, default, default!, default).ReturnsForAnyArgs(_item);
        _api.Items.UpdateAsync(default!, default!, default, default!, default!, default).ReturnsForAnyArgs(_item);

        await SendAsync(HttpMethod.Post, Items, "{}");
        await SendAsync(HttpMethod.Put, $"{Items}/some-id", "{}");

        var nothing = new ItemContent(null, null);
        await _api.Items.Received(1).CreateAsync("SHOP", null, nothing, null, _api.Ana.User, Arg.Any<CancellationToken>());
        await _api.Items.Received(1).UpdateAsync("SHOP", "some-id", null, nothing, _api.Ana.User, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_item_is_updated_based_on_a_revision()
    {
        _api.Items.UpdateAsync(default!, default!, default, default!, default!, default).ReturnsForAnyArgs(_item);

        await (await SendAsync(HttpMethod.Put, $"{Items}/some-id", """{ "revision": 2, "fields": { "title": "x" } }"""))
            .ReadAsync(HttpStatusCode.OK);

        await _api.Items.Received(1).UpdateAsync(
            "SHOP",
            "some-id",
            2,
            Arg.Is<ItemContent>(c => c.Path == null && c.Fields!.Count == 1),
            _api.Ana.User,
            Arg.Any<CancellationToken>());
    }

    // AC-4
    [Fact]
    public async Task A_change_that_comes_too_late_is_a_conflict()
    {
        _api.Items.ChangeStatusAsync("SHOP", "some-id", 2, "approved", _api.Ana.User, Arg.Any<CancellationToken>())
            .Returns(new Error(ErrorKind.Conflict, "item.staleRevision", "Too late."));

        var answer = await SendAsync(HttpMethod.Put, $"{Items}/some-id/status", """{ "revision": 2, "status": "approved" }""");

        await answer.ReadProblemAsync(HttpStatusCode.Conflict, "item.staleRevision");
    }

    [Theory]
    [InlineData("""{ "type": "REQ", "fields": { "title": "one", "title": "two" } }""")]
    [InlineData("""{ "type": "REQ", "type": "AC" }""")]
    [InlineData("""{ "type": "REQ", "links": [] }""")]
    [InlineData("""{ "type": "REQ", "fields": [ "title" ] }""")]
    [InlineData("""{ "type": "\ud800" }""")]
    [InlineData("""{ "type": "REQ", "fields": { "\ud800": "x" } }""")]
    public async Task A_request_that_cannot_be_understood_is_refused(string body)
    {
        await (await SendAsync(HttpMethod.Post, Items, body)).ReadProblemAsync(HttpStatusCode.BadRequest, "request.invalid");

        Assert.Empty(_api.Items.ReceivedCalls());
    }

    [Fact]
    public async Task Half_a_character_is_no_text()
    {
        _api.Items.CreateAsync(default!, default, default!, default, default!, default).ReturnsForAnyArgs(_item);

        await SendAsync(HttpMethod.Post, Items, """{ "type": "REQ", "fields": { "title": "\ud800" } }""");

        await _api.Items.Received(1).CreateAsync(
            "SHOP", "REQ", Arg.Is<ItemContent>(c => c.Fields!["title"] is JsonElement), null, _api.Ana.User, Arg.Any<CancellationToken>());
    }

    // AC-28
    [Fact]
    public async Task Every_parameter_of_a_search_is_a_condition()
    {
        _api.Items.SearchAsync(default!, default!, default).ReturnsForAnyArgs(new List<TypedItem> { _item });

        var answer = await _api.Client().GetAsync($"{Items}?q=%C3%BCber%20a%2Bb&type=REQ&type=AC&REQ:field.kind=functional&status", Ct);

        Assert.Single((await answer.ReadAsync(HttpStatusCode.OK)).GetProperty("items").EnumerateArray());
        await _api.Items.Received(1).SearchAsync(
            "SHOP",
            Arg.Is<IReadOnlyList<KeyValuePair<string, string>>>(c => c.SequenceEqual(new KeyValuePair<string, string>[]
            {
                new("q", "über a+b"), new("type", "REQ"), new("type", "AC"), new("REQ:field.kind", "functional"), new("status", ""),
            })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_conditions_of_a_search_are_described()
    {
        var json = await (await _api.Client().GetAsync("/openapi/v1.json", Ct)).ReadAsync(HttpStatusCode.OK);

        var search = json.GetProperty("paths").GetProperty("/v1/projects/{key}/items").GetProperty("get");
        Assert.Equal(
            ["key", "q", "type", "kind", "path", "status"],
            search.GetProperty("parameters").EnumerateArray().Select(p => p.GetProperty("name").GetString()));
        Assert.Contains("REQ:field.kind=functional", search.GetProperty("description").GetString());
    }

    [Fact]
    public async Task Versions_are_listed_and_read()
    {
        var version = _item.Item.Version;
        _api.Items.ListVersionsAsync("SHOP", "some-id", Arg.Any<CancellationToken>())
            .Returns(new List<ItemVersion> { version with { Version = 1, IsOpen = false }, version });
        _api.Items.GetVersionAsync("SHOP", "some-id", "2", Arg.Any<CancellationToken>())
            .Returns(new TypedVersion(version, _item.Item.Fields, _item.Type));

        var list = await (await _api.Client().GetAsync($"{Items}/some-id/versions", Ct)).ReadAsync(HttpStatusCode.OK);
        var one = await (await _api.Client().GetAsync($"{Items}/some-id/versions/2", Ct)).ReadAsync(HttpStatusCode.OK);

        Assert.Equal([false, true], list.GetProperty("items").EnumerateArray().Select(v => v.GetProperty("open").GetBoolean()));
        Assert.Equal(["version", "status", "open", "createdAtUtc", "createdBy"], list.GetProperty("items")[0].Names());
        Assert.Equal(["version", "status", "open", "createdAtUtc", "createdBy", "fields"], one.Names());
        Assert.Equal("Search", one.GetProperty("fields").GetProperty("title").GetString());
    }

    // AC-118, AC-119, AC-123
    [Fact]
    public async Task An_item_is_removed_based_on_a_revision()
    {
        _api.Items.RemoveAsync(default!, default!, default, default!, default).ReturnsForAnyArgs(
            Result.Success,
            new Error(ErrorKind.Invalid, "item.invalid", "No.", new Dictionary<string, string[]> { ["revision"] = ["Required."] }),
            new Error(ErrorKind.Conflict, "item.notObsolete", "Not yet."));

        var client = _api.Client();
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"{Items}/some-id?revision=3", Ct)).StatusCode);
        await (await client.DeleteAsync($"{Items}/some-id", Ct)).ReadProblemAsync(HttpStatusCode.BadRequest, "item.invalid");
        await (await client.DeleteAsync($"{Items}/some-id?revision=3", Ct)).ReadProblemAsync(HttpStatusCode.Conflict, "item.notObsolete");
        await (await client.DeleteAsync($"{Items}/some-id?revision=x", Ct)).ReadProblemAsync(HttpStatusCode.BadRequest, "request.invalid");

        await _api.Items.Received(2).RemoveAsync("SHOP", "some-id", 3, _api.Ana.User, Arg.Any<CancellationToken>());
        await _api.Items.Received(1).RemoveAsync("SHOP", "some-id", null, _api.Ana.User, Arg.Any<CancellationToken>());
    }

    // AC-109
    [Fact]
    public async Task The_history_says_who_changed_the_status_and_when()
    {
        var change = new StatusChange(1, "draft", "approved", _item.Item.CreatedAtUtc, _item.Item.CreatedBy);
        _api.Items.ListStatusChangesAsync("SHOP", "some-id", Arg.Any<CancellationToken>()).Returns(new List<StatusChange> { change });

        var json = await (await _api.Client().GetAsync($"{Items}/some-id/status-changes", Ct)).ReadAsync(HttpStatusCode.OK);

        var entry = Assert.Single(json.GetProperty("items").EnumerateArray());
        Assert.Equal(["version", "from", "to", "changedAtUtc", "changedBy"], entry.Names());
        Assert.Equal(("draft", "approved"), (entry.GetProperty("from").GetString(), entry.GetProperty("to").GetString()));
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string address, string body) => _api.Client().SendAsync(
        new HttpRequestMessage(method, address) { Content = new StringContent(body, Encoding.UTF8, "application/json") }, Ct);
}
