using System.Net;
using System.Text;
using System.Text.Json;
using NSubstitute;
using Wreq.Core.Common;
using Wreq.Api.Tests;
using Wreq.Core.Workflows;
using static Wreq.Api.Tests.TestData;

namespace Wreq.Api.Tests.Endpoints;

/// <summary>Endpoint mapping for /workflows: requests reach the right service method, results map to the right HTTP response.</summary>
public sealed class WorkflowEndpointTests : IDisposable
{
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    private Task<HttpResponseMessage> PostYamlAsync(string yaml) =>
        _api.Client.PostAsync(Url("/workflows"), new StringContent(yaml, Encoding.UTF8, "application/yaml"));

    [Fact]
    public async Task Post_passes_the_raw_body_to_upload_once_and_returns_201_with_location()
    {
        const string yaml = "schemaVersion: 1\nname: default\n";
        _api.Workflows.UploadAsync(yaml, Arg.Any<CancellationToken>())
            .Returns(new UploadedWorkflow(Summary(3), Created: true));

        var response = await PostYamlAsync(yaml);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("/workflows/default/3", response.Headers.Location?.ToString());
        await _api.Workflows.Received(1).UploadAsync(yaml, Arg.Any<CancellationToken>());
        Assert.Single(_api.Workflows.ReceivedCalls());
    }

    [Fact]
    public async Task Post_of_unchanged_file_returns_200()
    {
        _api.Workflows.UploadAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new UploadedWorkflow(Summary(3), Created: false));

        var response = await PostYamlAsync("unchanged");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Validation_error_becomes_400_with_errors_by_path()
    {
        _api.Workflows.UploadAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Error.Validation("workflow.invalid", "Not valid.", [new ValidationError("itemTypes.requirement.prefix", "Bad prefix.")]));

        var response = await PostYamlAsync("anything");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("workflow.invalid", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal("Bad prefix.", problem.RootElement.GetProperty("errors").GetProperty("itemTypes.requirement.prefix")[0].GetString());
    }

    [Fact]
    public async Task Conflict_becomes_409()
    {
        _api.Workflows.UploadAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Error.Conflict("workflow.concurrentUpload", "Try again."));

        var response = await PostYamlAsync("anything");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Too_large_file_is_rejected_before_reaching_the_service()
    {
        var response = await PostYamlAsync(new string('x', 256 * 1024 + 1));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Empty(_api.Workflows.ReceivedCalls());
    }

    private Task<HttpResponseMessage> ValidateAsync(string yaml) =>
        _api.Client.PostAsync(Url("/workflows/validate"), new StringContent(yaml, Encoding.UTF8, "application/yaml"));

    [Fact]
    public async Task Validate_passes_the_raw_body_to_validate_once_and_never_uploads()
    {
        const string yaml = "schemaVersion: 1\nname: default\n";
        _api.Workflows.Validate(yaml).Returns(Details().Definition);

        var response = await ValidateAsync(yaml);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(body.RootElement.GetProperty("valid").GetBoolean());
        Assert.Equal("default", body.RootElement.GetProperty("name").GetString());
        Assert.Equal("REQ", body.RootElement.GetProperty("definition").GetProperty("itemTypes")[0].GetProperty("prefix").GetString());
        _api.Workflows.Received(1).Validate(yaml);
        await _api.Workflows.DidNotReceive().UploadAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.Single(_api.Workflows.ReceivedCalls());
    }

    [Fact]
    public async Task Validate_invalid_file_becomes_400_with_errors_by_path()
    {
        _api.Workflows.Validate(Arg.Any<string>())
            .Returns(Error.Validation("workflow.invalid", "Not valid.", [new ValidationError("statuses", "Declare at least one status.")]));

        var response = await ValidateAsync("anything");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("workflow.invalid", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal("Declare at least one status.", problem.RootElement.GetProperty("errors").GetProperty("statuses")[0].GetString());
    }

    [Fact]
    public async Task Validate_too_large_file_is_rejected_before_reaching_the_service()
    {
        var response = await ValidateAsync(new string('x', 256 * 1024 + 1));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Empty(_api.Workflows.ReceivedCalls());
    }

    [Fact]
    public async Task Too_large_file_without_content_length_is_still_rejected()
    {
        using var content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(new string('x', 256 * 1024 + 1))));
        using var request = new HttpRequestMessage(HttpMethod.Post, Url("/workflows/validate")) { Content = content };
        request.Headers.TransferEncodingChunked = true;

        var response = await _api.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Empty(_api.Workflows.ReceivedCalls());
    }

    [Fact]
    public async Task Get_list_calls_list_once()
    {
        _api.Workflows.ListAsync(Arg.Any<CancellationToken>()).Returns([Summary(1), Summary(2)]);

        var response = await _api.Client.GetAsync(Url("/workflows"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(2, body.RootElement.GetArrayLength());
        await _api.Workflows.Received(1).ListAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_version_passes_route_values_to_get_once()
    {
        _api.Workflows.GetAsync("default", 2, Arg.Any<CancellationToken>()).Returns(Details(2));

        var response = await _api.Client.GetAsync(Url("/workflows/default/2"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(2, body.RootElement.GetProperty("version").GetInt32());
        Assert.Equal("enum", body.RootElement.GetProperty("definition").GetProperty("itemTypes")[0].GetProperty("fields")[0].GetProperty("type").GetString());
        await _api.Workflows.Received(1).GetAsync("default", 2, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_missing_version_becomes_404_problem()
    {
        _api.Workflows.GetAsync("default", 9, Arg.Any<CancellationToken>())
            .Returns(Error.NotFound("workflow.notFound", "No such version."));

        var response = await _api.Client.GetAsync(Url("/workflows/default/9"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Non_numeric_version_does_not_match_the_route()
    {
        var response = await _api.Client.GetAsync(Url("/workflows/default/latest"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(_api.Workflows.ReceivedCalls());
    }
}
