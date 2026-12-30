using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NSubstitute;
using Wreq.Core.Common;
using Wreq.Core.Users;
using static Wreq.Api.Tests.TestData;

namespace Wreq.Api.Tests.Endpoints;

public sealed class AccountEndpointTests : IDisposable
{
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task Sign_in_needs_no_token_and_gives_one()
    {
        _api.Account.SignInAsync("ana@example.com", "secret", Arg.Any<CancellationToken>()).Returns(new SignIn("wreq_x", Now, Ana));
        using var client = _api.CreateClient(null);

        var response = await client.PostAsJsonAsync(Url("/sign-in"), new { email = "ana@example.com", password = "secret" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await JsonAsync(response);
        Assert.Equal("wreq_x", body.GetProperty("token").GetString());
        Assert.Equal(Ana.Name, body.GetProperty("user").GetProperty("name").GetString());
        await _api.Account.Received(1).SignInAsync("ana@example.com", "secret", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Sign_in_errors_are_401_and_429()
    {
        using var client = _api.CreateClient(null);
        _api.Account.SignInAsync("a", "b", Arg.Any<CancellationToken>()).Returns(
            Error.Unauthorized("signIn.failed", "Not right."), Error.TooManyRequests("signIn.tooManyAttempts", "Wait."));

        var wrong = await client.PostAsJsonAsync(Url("/sign-in"), new { email = "a", password = "b" });
        var tooMany = await client.PostAsJsonAsync(Url("/sign-in"), new { email = "a", password = "b" });

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests), (wrong.StatusCode, tooMany.StatusCode));
        Assert.Equal("signIn.failed", (await JsonAsync(wrong)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Sign_out_ends_the_sign_in_of_the_request()
    {
        Assert.Equal(HttpStatusCode.NoContent, (await _api.Client.PostAsync(Url("/sign-out"), null)).StatusCode);

        await _api.Account.Received(1).SignOutAsync(ApiFactory.Ana, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Account_is_that_of_the_signed_in_user()
    {
        _api.Account.GetAsync(Ana.Id, Arg.Any<CancellationToken>()).Returns(new Account(Ana.Id, Ana.Name, "ana@example.com"));

        Assert.Equal("ana@example.com", (await JsonAsync(await _api.Client.GetAsync(Url("/account")))).GetProperty("email").GetString());
    }

    [Fact]
    public async Task Change_password_is_204_or_400_with_the_wrong_field()
    {
        _api.Account.ChangePasswordAsync(Ana.Id, "old", "new", Arg.Any<CancellationToken>()).Returns(
            true, Error.Validation("password.invalid", "Not changed.", [new ValidationError("currentPassword", "Not yours.")]));
        var body = new { currentPassword = "old", newPassword = "new" };

        Assert.Equal(HttpStatusCode.NoContent, (await _api.Client.PutAsJsonAsync(Url("/account/password"), body)).StatusCode);
        var wrong = await _api.Client.PutAsJsonAsync(Url("/account/password"), body);

        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal("Not yours.", (await JsonAsync(wrong)).GetProperty("errors").GetProperty("currentPassword")[0].GetString());
    }

    [Fact]
    public async Task Token_for_an_agent_is_shown_when_it_is_made_and_not_in_the_list()
    {
        var token = new AgentToken(Guid.NewGuid(), "Claude Code", Now, null, Now.AddDays(30));
        _api.Account.CreateAgentTokenAsync(Ana.Id, "Claude Code", 30, Arg.Any<CancellationToken>()).Returns(new NewAgentToken(token, "wreq_x"));
        _api.Account.ListAgentTokensAsync(Ana.Id, Arg.Any<CancellationToken>()).Returns([token]);

        var created = await _api.Client.PostAsJsonAsync(Url("/account/tokens"), new { name = "Claude Code", days = 30 });
        var listed = await _api.Client.GetStringAsync(Url("/account/tokens"));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("wreq_x", (await JsonAsync(created)).GetProperty("token").GetString());
        Assert.Contains(token.Id.ToString(), listed, StringComparison.Ordinal);
        Assert.DoesNotContain("wreq_x", listed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Withdraw_token_is_204_or_404()
    {
        var id = Guid.NewGuid();
        _api.Account.WithdrawAgentTokenAsync(Ana.Id, id, Arg.Any<CancellationToken>()).Returns(true, Error.NotFound("token.notFound", "No such token."));

        Assert.Equal(HttpStatusCode.NoContent, (await _api.Client.DeleteAsync(Url($"/account/tokens/{id}"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Client.DeleteAsync(Url($"/account/tokens/{id}"))).StatusCode);
    }
}
