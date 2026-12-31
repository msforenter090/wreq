using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Wreq.Api.Tests;

/// <summary>Rules that hold for all endpoints, so also for those that are added later.</summary>
public sealed class EveryEndpointTests(ApiHost api) : IClassFixture<ApiHost>
{
    private static readonly string[] _open = ["GET /openapi/{documentName}.json", "POST /v1/sign-in"];

    // What an agent may send although it is no GET, because it only reads.
    private static readonly string[] _openToAgents = ["POST /mcp", "POST /v1/workflows/validate"];

    private static readonly string[] _closedToAgents = ["GET /v1/account", "GET /v1/account/tokens"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // AC-91
    [Fact]
    public async Task Nothing_but_signing_in_and_the_documentation_works_without_a_token()
    {
        Assert.Subset(Endpoints().ToHashSet(), _open.ToHashSet());
        foreach (var endpoint in Endpoints().Except(_open))
        {
            foreach (var token in new[] { null, "unknown" })
            {
                using var answer = await SendAsync(endpoint, token);
                Assert.True(answer.StatusCode == HttpStatusCode.Unauthorized, $"{endpoint} answers {answer.StatusCode}");
                await answer.ReadProblemAsync(HttpStatusCode.Unauthorized, "auth.required");
                Assert.Equal("Bearer", answer.Headers.WwwAuthenticate.ToString());
            }
        }
    }

    // AC-97
    [Fact]
    public async Task An_agent_can_only_read_and_not_the_account()
    {
        foreach (var endpoint in Endpoints().Except(_open))
        {
            var isAllowed = _openToAgents.Contains(endpoint) || (endpoint.StartsWith("GET ") && !_closedToAgents.Contains(endpoint));
            using var answer = await SendAsync(endpoint, "agent");
            Assert.True(isAllowed == (answer.StatusCode != HttpStatusCode.Forbidden), $"{endpoint} answers {answer.StatusCode}");
            if (!isAllowed)
            {
                await answer.ReadProblemAsync(HttpStatusCode.Forbidden, "auth.readOnly");
            }
        }
    }

    // AC-91
    [Theory]
    [InlineData("/nowhere")]
    [InlineData("/v1/nowhere")]
    [InlineData("/account")]
    public async Task An_address_that_does_not_exist_is_only_found_out_after_signing_in(string address)
    {
        await (await api.Client(token: null).GetAsync(address, Ct)).ReadProblemAsync(HttpStatusCode.Unauthorized, "auth.required");
        await (await api.Client().GetAsync(address, Ct)).ReadProblemAsync(HttpStatusCode.NotFound, "address.notFound");
    }

    // AC-111
    [Fact]
    public async Task A_list_is_always_in_an_object()
    {
        var json = await (await api.Client(token: null).GetAsync("/openapi/v1.json", Ct)).ReadAsync(HttpStatusCode.OK);
        var answers =
            from path in json.GetProperty("paths").EnumerateObject()
            from method in path.Value.EnumerateObject()
            from response in method.Value.GetProperty("responses").EnumerateObject()
            where response.Value.TryGetProperty("content", out _)
            from content in response.Value.GetProperty("content").EnumerateObject()
            select (Name: $"{method.Name} {path.Name}", Schema: content.Value.GetProperty("schema"));

        Assert.NotEmpty(answers);
        Assert.All(answers, answer => Assert.False(
            answer.Schema.TryGetProperty("type", out var type) && type.ToString().Contains("array"), answer.Name));
    }

    private IEnumerable<string> Endpoints() => All().Select(endpoint => endpoint.Name);

    private IEnumerable<(string Name, RouteEndpoint Endpoint)> All() =>
        from endpoint in api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
        from method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []
        select ($"{method} /{endpoint.RoutePattern.RawText?.Trim('/')}", endpoint);

    private Task<HttpResponseMessage> SendAsync(string endpoint, string? token)
    {
        var (method, address) = (endpoint.Split(' ')[0], endpoint.Split(' ')[1].Replace("{", "").Replace("}", ""));
        var request = new HttpRequestMessage(new HttpMethod(method), address);
        if (method is "POST" or "PUT")
        {
            // With another content type, the request would not get as far as the endpoint.
            var accepted = All().Single(e => e.Name == endpoint).Endpoint.Metadata.GetMetadata<IAcceptsMetadata>();
            request.Content = new StringContent("{}", Encoding.UTF8, accepted?.ContentTypes[0] ?? "application/json");
        }

        return api.Client(token).SendAsync(request, Ct);
    }
}
