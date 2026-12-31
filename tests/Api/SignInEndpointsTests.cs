using System.Net;
using NSubstitute;
using Wreq.Core;
using Wreq.Core.Users;

namespace Wreq.Api.Tests;

public sealed class SignInEndpointsTests(ApiHost api) : IClassFixture<ApiHost>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Signing_in_answers_with_the_token_and_the_user_without_the_email_address()
    {
        var expires = new DateTime(2027, 1, 15, 8, 30, 0, 120, DateTimeKind.Utc);
        api.SignIns.SignInAsync("ana@example.org", "right", Arg.Any<CancellationToken>())
            .Returns(new NewSignIn("wreq_new", expires, api.Ana.User));

        var answer = await api.Client(token: null)
            .PostAsJsonAsync("/v1/sign-in", new { email = "ana@example.org", password = "right" }, Ct);

        var json = await answer.ReadAsync(HttpStatusCode.OK);
        Assert.Equal("wreq_new", json.GetProperty("token").GetString());
        Assert.Equal(expires, json.GetProperty("expiresAtUtc").GetDateTime());
        Assert.EndsWith("Z", json.GetProperty("expiresAtUtc").GetString());
        Assert.Equal(["id", "name"], json.GetProperty("user").Names());
        Assert.Equal("no-store", answer.Headers.CacheControl?.ToString());
        await api.SignIns.Received(1).SignInAsync("ana@example.org", "right", Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(ErrorKind.Invalid, HttpStatusCode.BadRequest)]
    [InlineData(ErrorKind.NotSignedIn, HttpStatusCode.Unauthorized)]
    [InlineData(ErrorKind.NotAllowed, HttpStatusCode.Forbidden)]
    [InlineData(ErrorKind.NotFound, HttpStatusCode.NotFound)]
    [InlineData(ErrorKind.Conflict, HttpStatusCode.Conflict)]
    [InlineData(ErrorKind.TooManyAttempts, HttpStatusCode.TooManyRequests)]
    public async Task An_expected_failure_is_answered_with_its_status_and_code(ErrorKind kind, HttpStatusCode status)
    {
        api.SignIns.SignInAsync(kind.ToString(), "x", Arg.Any<CancellationToken>()).Returns(new Error(kind, "some.code", "Why."));

        var answer = await api.Client(token: null).PostAsJsonAsync("/v1/sign-in", new { email = kind.ToString(), password = "x" }, Ct);

        var problem = await answer.ReadProblemAsync(status, "some.code");
        Assert.Equal("Why.", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task What_is_wrong_is_listed_by_place()
    {
        var problems = new Problems();
        problems.Add("email", "Required.");
        api.SignIns.SignInAsync("", "x", Arg.Any<CancellationToken>()).Returns(problems.ToError("signIn.invalid", "Not complete."));

        var answer = await api.Client(token: null).PostAsJsonAsync("/v1/sign-in", new { email = "", password = "x" }, Ct);

        var problem = await answer.ReadProblemAsync(HttpStatusCode.BadRequest, "signIn.invalid");
        Assert.Equal("Not complete.", problem.GetProperty("title").GetString());
        Assert.Equal("Required.", problem.GetProperty("errors").GetProperty("email")[0].GetString());
    }

    [Fact]
    public async Task Signing_out_ends_the_sign_in_of_the_request()
    {
        var answer = await api.Client().PostAsync("/v1/sign-out", null, Ct);

        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        await api.SignIns.Received(1).SignOutAsync(api.Ana, Arg.Any<CancellationToken>());
    }
}
