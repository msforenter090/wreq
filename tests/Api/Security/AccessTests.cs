using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using static Wreq.Api.Tests.TestData;

namespace Wreq.Api.Tests.Security;

/// <summary>Who may use which address. Goes through all endpoints there are, so a new one is covered as well.</summary>
public sealed class AccessTests : IDisposable
{
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    private IEnumerable<(HttpMethod Method, string Path, bool Open)> Endpoints() =>
        from endpoint in _api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
        from method in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["GET"]
        select (HttpMethod.Parse(method), Path(endpoint), endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null);

    private static string Path(RouteEndpoint endpoint) => "/" + string.Join('/', endpoint.RoutePattern.PathSegments.Select(s =>
        string.Concat(s.Parts.Select(p => p switch
        {
            Microsoft.AspNetCore.Routing.Patterns.RoutePatternLiteralPart l => l.Content,
            Microsoft.AspNetCore.Routing.Patterns.RoutePatternSeparatorPart d => d.Content,
            Microsoft.AspNetCore.Routing.Patterns.RoutePatternParameterPart { Name: "id" } => Guid.Empty.ToString(),
            Microsoft.AspNetCore.Routing.Patterns.RoutePatternParameterPart { Name: "version" } => "1",
            _ => "x",
        }))));

    private static async Task<HttpStatusCode> SendAsync(HttpClient client, HttpMethod method, string path)
    {
        using var request = new HttpRequestMessage(method, Url(path));
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    // AC-91
    [Theory]
    [InlineData(null)]
    [InlineData("unknown")]
    public async Task Without_a_valid_token_only_signing_in_and_the_documentation_answer(string? token)
    {
        using var client = _api.CreateClient(token);
        var endpoints = Endpoints().ToList();
        Assert.InRange(endpoints.Count, 25, 100);
        Assert.Equal(["/openapi/x.json", "/sign-in"], endpoints.Where(e => e.Open).Select(e => e.Path).Order(StringComparer.Ordinal));

        foreach (var (method, path, _) in endpoints.Where(e => !e.Open))
        {
            Assert.True(await SendAsync(client, method, path) == HttpStatusCode.Unauthorized, $"{method} {path}");
        }

        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(client, HttpMethod.Get, "/there-is-nothing-here"));
        Assert.Empty(_api.Projects.ReceivedCalls());
        Assert.Empty(_api.Items.ReceivedCalls());
        Assert.Empty(_api.Links.ReceivedCalls());
        Assert.Empty(_api.Workflows.ReceivedCalls());
    }

    [Fact]
    public async Task The_answer_says_that_a_token_is_needed()
    {
        using var client = _api.CreateClient(null);

        var response = await client.GetAsync(Url("/projects"));

        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.ToString());
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("auth.required", problem.RootElement.GetProperty("code").GetString());
    }

    // AC-97
    [Fact]
    public async Task The_token_of_an_agent_is_refused_wherever_something_can_be_changed_and_for_the_account()
    {
        using var client = _api.CreateClient("agent");
        var closed = Endpoints().Where(e => !e.Open && e.Path is not ("/mcp" or "/mcp/" or "/workflows/validate") &&
            (e.Method != HttpMethod.Get || e.Path.StartsWith("/account", StringComparison.Ordinal))).ToList();
        Assert.InRange(closed.Count, 14, 100);

        foreach (var (method, path, _) in closed)
        {
            Assert.True(await SendAsync(client, method, path) == HttpStatusCode.Forbidden, $"{method} {path}");
        }

        Assert.Empty(_api.Items.ReceivedCalls());
        Assert.Empty(_api.Links.ReceivedCalls());
        Assert.Equal(["AuthenticateAsync"], _api.Account.ReceivedCalls().Select(c => c.GetMethodInfo().Name).Distinct());
    }

    [Fact]
    public async Task The_token_of_an_agent_can_read_and_check_a_workflow_file()
    {
        using var client = _api.CreateClient("agent");
        _api.Projects.ListAsync(Arg.Any<CancellationToken>()).Returns([]);
        _api.Workflows.Validate("name: x").Returns(Core.Common.Error.Validation("workflow.invalid", "Not valid."));

        Assert.Equal(HttpStatusCode.OK, await SendAsync(client, HttpMethod.Get, "/projects"));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(Url("/workflows/validate"), new StringContent("name: x"))).StatusCode);
    }
}
