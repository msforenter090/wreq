using System.Net;
using System.Text;
using NSubstitute;
using Wreq.Core;
using Wreq.Core.Links;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Api.Tests;

public sealed class LinkEndpointsTests : IClassFixture<ApiHost>
{
    private const string Links = "/v1/projects/SHOP/links";

    private readonly ApiHost _api;
    private readonly TypedLink _link;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public LinkEndpointsTests(ApiHost api)
    {
        _api = api;
        _api.Links.ClearReceivedCalls();
        var ana = UserRef.To(api.Ana.User);
        var now = new DateTime(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        _link = new TypedLink(
            new Link(
                4711,
                Guid.NewGuid(),
                "verifies",
                new LinkEnd(4712, Guid.NewGuid(), "acceptanceCriterion", 5, "Order cancelled", 1, "draft", 4714),
                new LinkEnd(4713, Guid.NewGuid(), "requirement", 42, "Cancel an order", 3, "approved", 4715),
                2,
                now,
                ana,
                null,
                null),
            new LinkType("verifies", "acceptanceCriterion", "requirement", SuspectOnChange: true, IsRequired: true),
            new ItemType("acceptanceCriterion", ItemKind.Item, "AC", [], ["draft"], "draft", []),
            new ItemType("requirement", ItemKind.Item, "REQ", [], ["draft"], "draft", []));
    }

    // AC-24
    [Fact]
    public async Task A_link_is_answered_without_ids_of_the_database()
    {
        _api.Links.GetAsync("SHOP", "some-id", Arg.Any<CancellationToken>()).Returns(_link);

        var json = await (await _api.Client("agent").GetAsync($"{Links}/some-id", Ct)).ReadAsync(HttpStatusCode.OK);

        Assert.Equal(
            ["id", "type", "from", "to", "suspect", "reviewedVersion", "createdAtUtc", "createdBy", "reviewedAtUtc", "reviewedBy"],
            json.Names());
        Assert.Equal(_link.Link.PublicId, json.GetProperty("id").GetGuid());
        Assert.Equal(
            $$"""{"id":"{{_link.Link.From.PublicId}}","number":"AC-5","type":"acceptanceCriterion","version":1}""",
            json.GetProperty("from").GetRawText());
        Assert.Equal(
            $$"""{"id":"{{_link.Link.To.PublicId}}","number":"REQ-42","type":"requirement","version":3}""",
            json.GetProperty("to").GetRawText());
        Assert.Equal((true, 2), (json.GetProperty("suspect").GetBoolean(), json.GetProperty("reviewedVersion").GetInt32()));
        Assert.Equal(["id", "name"], json.GetProperty("createdBy").Names());
        Assert.DoesNotContain("471", json.ToString().Replace(_link.Link.PublicId.ToString(), "")
            .Replace(_link.Link.From.PublicId.ToString(), "")
            .Replace(_link.Link.To.PublicId.ToString(), "")
            .Replace(_api.Ana.User.PublicId.ToString(), ""));
    }

    // AC-32
    [Fact]
    public async Task A_link_is_created_with_the_values_of_the_request()
    {
        _api.Links.CreateAsync("SHOP", "verifies", "a", "b", _api.Ana.User, Arg.Any<CancellationToken>()).Returns(_link);

        var answer = await SendAsync(HttpMethod.Post, Links, """{ "type": "verifies", "from": "a", "to": "b" }""");

        await answer.ReadAsync(HttpStatusCode.Created);
        Assert.Equal($"{Links}/{_link.Link.PublicId}", answer.Headers.Location?.ToString());
    }

    // AC-34, AC-33
    [Fact]
    public async Task A_link_that_is_refused_says_why()
    {
        _api.Links.CreateAsync(default!, default, default, default, default!, default).ReturnsForAnyArgs(
            new Error(ErrorKind.Conflict, "link.exists", "There is one."),
            new Error(ErrorKind.Invalid, "link.invalid", "No.", new Dictionary<string, string[]> { ["from"] = ["Wrong."] }));

        await (await SendAsync(HttpMethod.Post, Links, "{}")).ReadProblemAsync(HttpStatusCode.Conflict, "link.exists");
        var problem = await (await SendAsync(HttpMethod.Post, Links, "{}")).ReadProblemAsync(HttpStatusCode.BadRequest, "link.invalid");

        Assert.Equal("""{"from":["Wrong."]}""", problem.GetProperty("errors").GetRawText());
        await _api.Links.Received(2).CreateAsync("SHOP", null, null, null, _api.Ana.User, Arg.Any<CancellationToken>());
    }

    // AC-36, AC-54
    [Fact]
    public async Task A_link_is_removed_unless_it_has_to_stay()
    {
        _api.Links.RemoveAsync("SHOP", "some-id", _api.Ana.User, Arg.Any<CancellationToken>())
            .Returns(Result.Success, new Error(ErrorKind.Conflict, "link.required", "The last one."));

        var client = _api.Client();
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"{Links}/some-id", Ct)).StatusCode);
        await (await client.DeleteAsync($"{Links}/some-id", Ct)).ReadProblemAsync(HttpStatusCode.Conflict, "link.required");
    }

    // AC-3
    [Fact]
    public async Task A_review_names_the_version_that_was_checked()
    {
        _api.Links.ReviewAsync(default!, default!, default, default!, default).ReturnsForAnyArgs(_link);

        await (await SendAsync(HttpMethod.Put, $"{Links}/some-id/review", """{ "version": 3 }""")).ReadAsync(HttpStatusCode.OK);
        await (await SendAsync(HttpMethod.Put, $"{Links}/some-id/review", "{}")).ReadAsync(HttpStatusCode.OK);

        await _api.Links.Received(1).ReviewAsync("SHOP", "some-id", 3, _api.Ana.User, Arg.Any<CancellationToken>());
        await _api.Links.Received(1).ReviewAsync("SHOP", "some-id", null, _api.Ana.User, Arg.Any<CancellationToken>());
    }

    // AC-35, AC-58
    [Fact]
    public async Task Every_parameter_of_a_search_is_a_condition()
    {
        _api.Links.SearchAsync(default!, default!, default).ReturnsForAnyArgs(new List<TypedLink> { _link });

        var answer = await _api.Client().GetAsync($"{Links}?suspect=true&item=x&other", Ct);

        Assert.Single((await answer.ReadAsync(HttpStatusCode.OK)).GetProperty("items").EnumerateArray());
        await _api.Links.Received(1).SearchAsync(
            "SHOP",
            Arg.Is<IReadOnlyList<KeyValuePair<string, string>>>(c => c.SequenceEqual(
                new KeyValuePair<string, string>[] { new("suspect", "true"), new("item", "x"), new("other", "") })),
            Arg.Any<CancellationToken>());
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string address, string body) => _api.Client().SendAsync(
        new HttpRequestMessage(method, address) { Content = new StringContent(body, Encoding.UTF8, "application/json") }, Ct);
}
