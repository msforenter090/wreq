using System.Net;
using System.Text;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Wreq.Api.Tests;

/// <summary>What happens to requests that do not get as far as a service.</summary>
public sealed class RequestTests(ApiHost api) : IClassFixture<ApiHost>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("""{ "name": """, "")]
    [InlineData("""{ "name": 5 }""", "name")]
    [InlineData("""{ "name": "x", "dayz": 5 }""", "dayz")]
    [InlineData("", "")]
    public async Task A_body_that_cannot_be_read_has_a_code_and_names_the_place(string body, string place)
    {
        var answer = await SendAsync(HttpMethod.Post, "/v1/account/tokens", new StringContent(body, Encoding.UTF8, "application/json"));

        var problem = await answer.ReadProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        Assert.Contains(place, problem.GetProperty("detail").GetString());
        await api.Account.DidNotReceiveWithAnyArgs().CreateTokenAsync(default!, default, default, default);
    }

    [Fact]
    public async Task Another_content_type_has_a_code() =>
        await (await SendAsync(HttpMethod.Post, "/v1/account/tokens", new StringContent("x", Encoding.UTF8, "text/plain")))
            .ReadProblemAsync(HttpStatusCode.UnsupportedMediaType, "request.unsupportedContentType");

    [Fact]
    public async Task Another_method_has_a_code() =>
        await (await SendAsync(HttpMethod.Patch, "/v1/account")).ReadProblemAsync(
            HttpStatusCode.MethodNotAllowed, "address.methodNotAllowed");

    [Fact]
    public async Task A_bug_is_answered_without_its_details()
    {
        api.Account.ListTokensAsync(default!, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("The secret reason"));

        var answer = await SendAsync(HttpMethod.Get, "/v1/account/tokens");

        await answer.ReadProblemAsync(HttpStatusCode.InternalServerError, "server.error");
        Assert.DoesNotContain("secret reason", await answer.Content.ReadAsStringAsync(Ct));
    }

    // AC-88
    [Theory]
    [InlineData("localhost", HttpStatusCode.OK)]
    [InlineData("localhost:5080", HttpStatusCode.OK)]
    [InlineData("127.0.0.1", HttpStatusCode.OK)]
    [InlineData("[::1]:5080", HttpStatusCode.OK)]
    [InlineData("wreq.example.org", HttpStatusCode.BadRequest)]
    [InlineData("localhost.example.org", HttpStatusCode.BadRequest)]
    public async Task Only_the_names_of_this_computer_are_answered(string host, HttpStatusCode expected)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/v1/account") { Headers = { Host = host } };

        Assert.Equal(expected, (await api.Client().SendAsync(request, Ct)).StatusCode);
    }

    // AC-43
    [Theory]
    [InlineData("/swagger/index.html")]
    [InlineData("/openapi/v1.json")]
    public async Task The_documentation_opens_without_a_token(string address) =>
        Assert.Equal(HttpStatusCode.OK, (await api.Client(token: null).GetAsync(address, Ct)).StatusCode);

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string address, HttpContent? content = null) =>
        api.Client().SendAsync(new HttpRequestMessage(method, address) { Content = content }, Ct);
}
