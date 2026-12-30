using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NSubstitute;
using Wreq.Api.Tests;
using Wreq.Core.Common;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;
using static Wreq.Api.Tests.TestData;

namespace Wreq.Api.Tests.Endpoints;

/// <summary>Endpoint mapping for /projects.</summary>
public sealed class ProjectEndpointTests : IDisposable
{
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    private static ProjectSummary Project(string key = "WREQ") => new(key, "wreq", "default", 1, Now);

    [Fact]
    public async Task Post_maps_the_body_to_create_once_and_returns_201_with_location()
    {
        _api.Projects.CreateAsync(Arg.Any<CreateProject>(), Arg.Any<CancellationToken>()).Returns(Project());

        var response = await _api.Client.PostAsJsonAsync(
            Url("/projects"), new { key = "WREQ", name = "wreq", workflow = new { name = "default", version = 1 } });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("/projects/WREQ", response.Headers.Location?.ToString());
        await _api.Projects.Received(1).CreateAsync(new CreateProject("WREQ", "wreq", "default", 1), Arg.Any<CancellationToken>());
        Assert.Single(_api.Projects.ReceivedCalls());
    }

    [Fact]
    public async Task Missing_fields_reach_the_service_as_empty_values_for_it_to_validate()
    {
        _api.Projects.CreateAsync(Arg.Any<CreateProject>(), Arg.Any<CancellationToken>())
            .Returns(Error.Validation("project.invalid", "Not valid.", [new ValidationError("key", "Required.")]));

        var response = await _api.Client.PostAsJsonAsync(Url("/projects"), new { name = "wreq" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await _api.Projects.Received(1).CreateAsync(new CreateProject("", "wreq", "", null), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(ErrorKind.NotFound, HttpStatusCode.NotFound)]
    [InlineData(ErrorKind.Conflict, HttpStatusCode.Conflict)]
    public async Task Service_errors_map_to_status_codes(ErrorKind kind, HttpStatusCode expected)
    {
        _api.Projects.CreateAsync(Arg.Any<CreateProject>(), Arg.Any<CancellationToken>())
            .Returns(new Error(kind, "some.code", "Message."));

        var response = await _api.Client.PostAsJsonAsync(
            Url("/projects"), new { key = "WREQ", name = "wreq", workflow = new { name = "default" } });

        Assert.Equal(expected, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("some.code", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Get_list_calls_list_once()
    {
        _api.Projects.ListAsync(Arg.Any<CancellationToken>()).Returns([Project("A1"), Project("B2")]);

        var response = await _api.Client.GetAsync(Url("/projects"));

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(2, body.RootElement.GetArrayLength());
        Assert.Equal(1, body.RootElement[0].GetProperty("workflow").GetProperty("version").GetInt32());
        await _api.Projects.Received(1).ListAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_by_key_passes_the_key_to_get_once()
    {
        _api.Projects.GetAsync("WREQ", Arg.Any<CancellationToken>()).Returns(Project());

        var response = await _api.Client.GetAsync(Url("/projects/WREQ"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await _api.Projects.Received(1).GetAsync("WREQ", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_unknown_key_becomes_404()
    {
        _api.Projects.GetAsync("NOPE", Arg.Any<CancellationToken>()).Returns(Error.NotFound("project.notFound", "No."));

        var response = await _api.Client.GetAsync(Url("/projects/NOPE"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Get_workflow_calls_get_workflow_once_and_nothing_else()
    {
        _api.Projects.GetWorkflowAsync("WREQ", Arg.Any<CancellationToken>()).Returns(Details(1));

        var response = await _api.Client.GetAsync(Url("/projects/WREQ/workflow"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await _api.Projects.Received(1).GetWorkflowAsync("WREQ", Arg.Any<CancellationToken>());
        Assert.Single(_api.Projects.ReceivedCalls());
        Assert.Empty(_api.Workflows.ReceivedCalls());
    }

    [Fact]
    public async Task Get_item_types_calls_the_service_once_without_a_kind_filter()
    {
        _api.Projects.GetItemTypesAsync("WREQ", null, Arg.Any<CancellationToken>()).Returns(Details(1).Definition.ItemTypes.ToList());

        var response = await _api.Client.GetAsync(Url("/projects/WREQ/item-types"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var type = body.RootElement.EnumerateArray().Single();
        Assert.Equal("requirement", type.GetProperty("name").GetString());
        Assert.Equal("item", type.GetProperty("kind").GetString());
        Assert.Equal("draft", type.GetProperty("initialStatus").GetString());
        await _api.Projects.Received(1).GetItemTypesAsync("WREQ", null, Arg.Any<CancellationToken>());
        Assert.Single(_api.Projects.ReceivedCalls());
    }

    [Theory]
    [InlineData("document", ItemKind.Document)]
    [InlineData("item", ItemKind.Item)]
    public async Task Get_item_types_passes_the_kind_filter(string query, ItemKind expected)
    {
        _api.Projects.GetItemTypesAsync("WREQ", expected, Arg.Any<CancellationToken>()).Returns(new List<ItemTypeDefinition>());

        var response = await _api.Client.GetAsync(Url($"/projects/WREQ/item-types?kind={query}"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await _api.Projects.Received(1).GetItemTypesAsync("WREQ", expected, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_item_types_with_unknown_kind_is_400_and_does_not_call_the_service()
    {
        var response = await _api.Client.GetAsync(Url("/projects/WREQ/item-types?kind=folder"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("kind", out _));
        Assert.Empty(_api.Projects.ReceivedCalls());
    }

    [Fact]
    public async Task Get_item_types_of_unknown_project_is_404()
    {
        _api.Projects.GetItemTypesAsync("NOPE", null, Arg.Any<CancellationToken>())
            .Returns(Error.NotFound("project.notFound", "Project 'NOPE' does not exist."));

        var response = await _api.Client.GetAsync(Url("/projects/NOPE/item-types"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Delete_deletes_once_and_returns_204()
    {
        _api.Projects.DeleteAsync("WREQ", Arg.Any<CancellationToken>()).Returns(true);

        var response = await _api.Client.DeleteAsync(Url("/projects/WREQ"));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await _api.Projects.Received(1).DeleteAsync("WREQ", Arg.Any<CancellationToken>());
        Assert.Single(_api.Projects.ReceivedCalls());
    }

    [Fact]
    public async Task Delete_of_a_missing_project_is_404()
    {
        _api.Projects.DeleteAsync("NOPE", Arg.Any<CancellationToken>()).Returns(Error.NotFound("project.notFound", "No."));

        var response = await _api.Client.DeleteAsync(Url("/projects/NOPE"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
