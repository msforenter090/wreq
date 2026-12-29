using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NSubstitute;
using Wreq.Core.Common;
using Wreq.Core.Links;
using static Wreq.Api.Tests.TestData;

namespace Wreq.Api.Tests.Endpoints;

/// <summary>Endpoint mapping for /projects/{key}/links.</summary>
public sealed class LinkEndpointTests : IDisposable
{
    private static readonly Guid From = Guid.Parse("00000000-0000-4000-8000-000000000002");
    private static readonly Guid To = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly Guid Id = Guid.Parse("00000000-0000-4000-8000-0000000000aa");
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    private static Link Link() => new(
        Id, "verifies", new LinkedItem(From, "acceptanceCriterion", 1), new LinkedItem(To, "requirement", 3), false, 3, Now, SystemUser.Name);

    [Fact]
    public async Task Post_maps_the_body_to_create_once_and_returns_201_with_location()
    {
        _api.Links.CreateAsync("WREQ", Arg.Any<CreateLink>(), Arg.Any<CancellationToken>()).Returns(Link());

        var response = await _api.Client.PostAsJsonAsync(Url("/projects/WREQ/links"), new { type = "verifies", from = From, to = To });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"/projects/WREQ/links/{Id}", response.Headers.Location?.ToString());
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(To.ToString(), body.RootElement.GetProperty("to").GetProperty("id").GetString());
        Assert.False(body.RootElement.GetProperty("suspect").GetBoolean());
        await _api.Links.Received(1).CreateAsync("WREQ", new CreateLink("verifies", From, To), Arg.Any<CancellationToken>());
        Assert.Single(_api.Links.ReceivedCalls());
    }

    [Fact]
    public async Task Existing_link_is_409()
    {
        _api.Links.CreateAsync("WREQ", Arg.Any<CreateLink>(), Arg.Any<CancellationToken>()).Returns(Error.Conflict("link.exists", "Exists."));

        var response = await _api.Client.PostAsJsonAsync(Url("/projects/WREQ/links"), new { type = "verifies", from = From, to = To });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task List_passes_item_type_and_suspect_once()
    {
        _api.Links.ListAsync("WREQ", To, "verifies", true, Arg.Any<CancellationToken>()).Returns(new List<Link> { Link() });

        var response = await _api.Client.GetAsync(Url($"/projects/WREQ/links?item={To}&type=verifies&suspect=true"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await _api.Links.Received(1).ListAsync("WREQ", To, "verifies", true, Arg.Any<CancellationToken>());
        Assert.Single(_api.Links.ReceivedCalls());
    }

    [Fact]
    public async Task List_without_filters_passes_nulls()
    {
        _api.Links.ListAsync("WREQ", null, null, null, Arg.Any<CancellationToken>()).Returns(new List<Link>());

        await _api.Client.GetAsync(Url("/projects/WREQ/links"));

        await _api.Links.Received(1).ListAsync("WREQ", null, null, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_calls_the_service_once()
    {
        _api.Links.GetAsync("WREQ", Id, Arg.Any<CancellationToken>()).Returns(Link());

        var response = await _api.Client.GetAsync(Url($"/projects/WREQ/links/{Id}"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await _api.Links.Received(1).GetAsync("WREQ", Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Delete_removes_once_and_returns_204()
    {
        _api.Links.RemoveAsync("WREQ", Id, Arg.Any<CancellationToken>()).Returns(true);

        var response = await _api.Client.DeleteAsync(Url($"/projects/WREQ/links/{Id}"));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await _api.Links.Received(1).RemoveAsync("WREQ", Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Delete_missing_link_is_404()
    {
        _api.Links.RemoveAsync("WREQ", Id, Arg.Any<CancellationToken>()).Returns(Error.NotFound("link.notFound", "No."));

        var response = await _api.Client.DeleteAsync(Url($"/projects/WREQ/links/{Id}"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Delete_of_the_last_required_link_is_409()
    {
        _api.Links.RemoveAsync("WREQ", Id, Arg.Any<CancellationToken>()).Returns(Error.Conflict("link.required", "No."));

        var response = await _api.Client.DeleteAsync(Url($"/projects/WREQ/links/{Id}"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Review_passes_the_version_once_and_returns_the_link()
    {
        _api.Links.ReviewAsync("WREQ", Id, 3, Arg.Any<CancellationToken>()).Returns(Link() with { ReviewedAtUtc = Now, ReviewedBy = SystemUser.Name });

        var response = await _api.Client.PutAsJsonAsync(Url($"/projects/WREQ/links/{Id}/review"), new { version = 3 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(3, body.RootElement.GetProperty("reviewedVersion").GetInt32());
        Assert.Equal(3, body.RootElement.GetProperty("to").GetProperty("version").GetInt32());
        Assert.Equal(SystemUser.Name, body.RootElement.GetProperty("reviewedBy").GetString());
        await _api.Links.Received(1).ReviewAsync("WREQ", Id, 3, Arg.Any<CancellationToken>());
        Assert.Single(_api.Links.ReceivedCalls());
    }

    [Fact]
    public async Task Review_without_a_version_passes_null_and_conflict_is_409()
    {
        _api.Links.ReviewAsync("WREQ", Id, null, Arg.Any<CancellationToken>())
            .Returns(Error.Validation("link.invalid", "No.", [new ValidationError("version", "Required.")]));
        _api.Links.ReviewAsync("WREQ", Id, 2, Arg.Any<CancellationToken>()).Returns(Error.Conflict("link.staleReview", "No."));

        var missing = await _api.Client.PutAsJsonAsync(Url($"/projects/WREQ/links/{Id}/review"), new { });
        var stale = await _api.Client.PutAsJsonAsync(Url($"/projects/WREQ/links/{Id}/review"), new { version = 2 });

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.Conflict), (missing.StatusCode, stale.StatusCode));
    }
}
