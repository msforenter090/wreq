using System.Net;
using NSubstitute;
using Wreq.Core;
using Wreq.Core.Users;

namespace Wreq.Api.Tests;

public sealed class AccountEndpointsTests(ApiHost api) : IClassFixture<ApiHost>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_account_is_the_one_place_with_the_email_address()
    {
        var json = await (await api.Client().GetAsync("/v1/account", Ct)).ReadAsync(HttpStatusCode.OK);

        Assert.Equal(["id", "name", "email"], json.Names());
        Assert.Equal(api.Ana.User.PublicId, json.GetProperty("id").GetGuid());
        Assert.Equal("ana@example.org", json.GetProperty("email").GetString());
    }

    [Fact]
    public async Task A_password_is_changed_for_the_user_of_the_request()
    {
        api.Account.ChangePasswordAsync(api.Ana, "old", "new", Arg.Any<CancellationToken>()).Returns(Result.Success);

        var answer = await api.Client().PutAsJsonAsync(
            "/v1/account/password", new { currentPassword = "old", newPassword = "new" }, Ct);

        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        await api.Account.Received(1).ChangePasswordAsync(api.Ana, "old", "new", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Tokens_are_listed_without_their_secrets()
    {
        api.Account.ListTokensAsync(api.Ana, Arg.Any<CancellationToken>()).Returns([api.Agent.Token]);

        var json = await (await api.Client().GetAsync("/v1/account/tokens", Ct)).ReadAsync(HttpStatusCode.OK);

        var token = Assert.Single(json.GetProperty("items").EnumerateArray());
        Assert.Equal(["id", "name", "createdAtUtc", "lastUsedAtUtc", "expiresAtUtc"], token.Names());
        Assert.Equal(api.Agent.Token.PublicId, token.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task A_new_token_is_shown_in_the_answer()
    {
        api.Account.CreateTokenAsync(api.Ana, "Claude Code", 30, Arg.Any<CancellationToken>())
            .Returns(new NewAgentToken("wreq_new", api.Agent.Token));

        var answer = await api.Client().PostAsJsonAsync("/v1/account/tokens", new { name = "Claude Code", days = 30 }, Ct);

        var json = await answer.ReadAsync(HttpStatusCode.Created);
        Assert.Equal("wreq_new", json.GetProperty("token").GetString());
        await api.Account.Received(1).CreateTokenAsync(api.Ana, "Claude Code", 30, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_days_of_a_token_can_be_left_out()
    {
        api.Account.CreateTokenAsync(api.Ana, "No days", null, Arg.Any<CancellationToken>())
            .Returns(new NewAgentToken("wreq_new", api.Agent.Token));

        var answer = await api.Client().PostAsJsonAsync("/v1/account/tokens", new { name = "No days" }, Ct);

        Assert.Equal(HttpStatusCode.Created, answer.StatusCode);
        await api.Account.Received(1).CreateTokenAsync(api.Ana, "No days", null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_token_is_withdrawn_by_its_id()
    {
        api.Account.WithdrawTokenAsync(api.Ana, "some-id", Arg.Any<CancellationToken>()).Returns(Result.Success);

        var answer = await api.Client().DeleteAsync("/v1/account/tokens/some-id", Ct);

        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        await api.Account.Received(1).WithdrawTokenAsync(api.Ana, "some-id", Arg.Any<CancellationToken>());
    }
}
