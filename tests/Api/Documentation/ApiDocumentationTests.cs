using System.Net;
using System.Text.Json;
using static Wreq.Api.Tests.TestData;

namespace Wreq.Api.Tests.Documentation;

/// <summary>The OpenAPI document and Swagger UI. WebApplicationFactory runs in Development, where both are served.</summary>
public sealed class ApiDocumentationTests : IDisposable
{
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task OpenApi_document_lists_every_route()
    {
        using var document = JsonDocument.Parse(await _api.Client.GetStringAsync(Url("/openapi/v1.json")));

        var paths = document.RootElement.GetProperty("paths").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal);
        Assert.Equal(
            ["/projects", "/projects/{key}", "/projects/{key}/item-types", "/projects/{key}/items", "/projects/{key}/items/{id}",
             "/projects/{key}/items/{id}/status", "/projects/{key}/items/{id}/versions", "/projects/{key}/items/{id}/versions/{version}",
             "/projects/{key}/links", "/projects/{key}/links/{id}", "/projects/{key}/links/{id}/review",
             "/projects/{key}/workflow", "/workflows", "/workflows/validate", "/workflows/{name}/{version}"],
            paths);
    }

    [Fact]
    public async Task Swagger_ui_is_served_and_points_at_the_openapi_document()
    {
        var page = await _api.Client.GetAsync(Url("/swagger/index.html"));
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal("text/html", page.Content.Headers.ContentType?.MediaType);

        var config = await _api.Client.GetStringAsync(Url("/swagger/index.js"));
        Assert.Contains("/openapi/v1.json", config, StringComparison.Ordinal);
    }
}
