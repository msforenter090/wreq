using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NSubstitute;
using Wreq.Core.Common;
using Wreq.Core.Items;
using Wreq.Core.Workflows;
using static Wreq.Api.Tests.TestData;

namespace Wreq.Api.Tests.Endpoints;

/// <summary>Endpoint mapping for /projects/{key}/items.</summary>
public sealed class ItemEndpointTests : IDisposable
{
    private static readonly Guid Id = Guid.Parse("3f2b8c1e-0000-4000-8000-000000000001");
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    private static StoredItem Item() => new(
        Id, "WREQ", "requirement", ItemPath.Parse("~/requirements").Value!, 1, "draft",
        new Dictionary<string, FieldValue> { ["title"] = FieldValue.Text("Pin"), ["estimate"] = FieldValue.Integer(3) },
        Now, SystemUser.Name, Now, SystemUser.Name);

    [Fact]
    public async Task Post_maps_the_body_to_create_once_and_returns_201_with_location()
    {
        _api.Items.CreateAsync("WREQ", Arg.Any<CreateItem>(), Arg.Any<CancellationToken>()).Returns(Item());

        var response = await _api.Client.PostAsJsonAsync(
            Url("/projects/WREQ/items"),
            new { type = "REQ", path = "~/requirements", fields = new { title = "Pin", estimate = 3, ratio = 2.5, flag = true } });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"/projects/WREQ/items/{Id}", response.Headers.Location?.ToString());
        await _api.Items.Received(1).CreateAsync(
            "WREQ",
            Arg.Is<CreateItem>(r => r.Type == "REQ" && r.Path == "~/requirements" &&
                (string)r.Fields["title"]! == "Pin" && (long)r.Fields["estimate"]! == 3 &&
                r.Fields["ratio"] is JsonElement && r.Fields["flag"] is JsonElement),
            Arg.Any<CancellationToken>());
        Assert.Single(_api.Items.ReceivedCalls());
    }

    [Fact]
    public async Task Response_shows_the_public_id_the_path_with_tilde_and_plain_field_values()
    {
        _api.Items.GetAsync("WREQ", Id, Arg.Any<CancellationToken>()).Returns(Item());

        using var body = JsonDocument.Parse(await _api.Client.GetStringAsync(Url($"/projects/WREQ/items/{Id}")));

        var root = body.RootElement;
        Assert.Equal(Id.ToString(), root.GetProperty("id").GetString());
        Assert.Equal("~/requirements", root.GetProperty("path").GetString());
        Assert.Equal("Pin", root.GetProperty("fields").GetProperty("title").GetString());
        Assert.Equal(3, root.GetProperty("fields").GetProperty("estimate").GetInt64());
        Assert.Equal(SystemUser.Name, root.GetProperty("createdBy").GetString());
        await _api.Items.Received(1).GetAsync("WREQ", Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Post_validation_error_is_400_with_paths()
    {
        _api.Items.CreateAsync("WREQ", Arg.Any<CreateItem>(), Arg.Any<CancellationToken>())
            .Returns(Error.Validation("item.invalid", "Not valid.", [new ValidationError("fields.title", "Required.")]));

        var response = await _api.Client.PostAsJsonAsync(Url("/projects/WREQ/items"), new { type = "REQ" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("fields.title", out _));
    }

    [Fact]
    public async Task Put_maps_the_body_to_update_once()
    {
        _api.Items.UpdateAsync("WREQ", Id, Arg.Any<UpdateItem>(), Arg.Any<CancellationToken>()).Returns(Item());

        var response = await _api.Client.PutAsJsonAsync(Url($"/projects/WREQ/items/{Id}"), new { fields = new { title = "New" } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await _api.Items.Received(1).UpdateAsync(
            "WREQ", Id, Arg.Is<UpdateItem>(r => r.Path == null && (string)r.Fields["title"]! == "New"), Arg.Any<CancellationToken>());
        Assert.Single(_api.Items.ReceivedCalls());
    }

    [Fact]
    public async Task Missing_item_is_404()
    {
        _api.Items.GetAsync("WREQ", Id, Arg.Any<CancellationToken>()).Returns(Error.NotFound("item.notFound", "No."));

        var response = await _api.Client.GetAsync(Url($"/projects/WREQ/items/{Id}"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Id_that_is_not_a_uuid_is_404_without_calling_the_service()
    {
        var response = await _api.Client.GetAsync(Url("/projects/WREQ/items/42"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(_api.Items.ReceivedCalls());
    }

    [Fact]
    public async Task List_parses_the_query_and_calls_the_service_once()
    {
        _api.Items.ListAsync("WREQ", Arg.Any<ItemSearch>(), Arg.Any<CancellationToken>()).Returns(new List<StoredItem> { Item() });

        var response = await _api.Client.GetAsync(Url("/projects/WREQ/items?type=REQ&kind=item&path=~/requirements&REQ:field.kind=functional"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await _api.Items.Received(1).ListAsync(
            "WREQ",
            Arg.Is<ItemSearch>(s => s.Type == "REQ" && s.Kind == ItemKind.Item && s.Path!.Value == "/requirements" &&
                s.Fields.Single() == new FieldFilter("REQ", "kind", "functional")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task List_with_star_prefix_reaches_the_service()
    {
        _api.Items.ListAsync("WREQ", Arg.Any<ItemSearch>(), Arg.Any<CancellationToken>()).Returns(new List<StoredItem>());

        await _api.Client.GetAsync(Url("/projects/WREQ/items?*:field.kind=functional"));

        await _api.Items.Received(1).ListAsync(
            "WREQ", Arg.Is<ItemSearch>(s => s.Fields.Single().Prefix == "*"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task List_with_an_invalid_query_is_400_without_calling_the_service()
    {
        var response = await _api.Client.GetAsync(Url("/projects/WREQ/items?colour=red"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("colour", out _));
        Assert.Empty(_api.Items.ReceivedCalls());
    }
}
