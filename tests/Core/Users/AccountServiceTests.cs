using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Wreq.Core.Users;

namespace Wreq.Core.Tests.Users;

public sealed class AccountServiceTests
{
    private const string NewPassword = "correct horse battery";

    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly IAccessTokenRepository _tokens = Substitute.For<IAccessTokenRepository>();
    private readonly IPasswordHasher _hasher = Substitute.For<IPasswordHasher>();
    private readonly AccountService _service;
    private readonly Caller _caller = TestUsers.Caller();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public AccountServiceTests()
    {
        var time = new FakeTimeProvider(TestUsers.Now);
        _service = new AccountService(_users, _tokens, _hasher, new SignInThrottle(time), time);
        _hasher.Verify("hash", "right").Returns(true);
        _hasher.Hash(NewPassword).Returns("new hash");
        _users.SetPasswordAsync(default, default!, default, default, default).ReturnsForAnyArgs(true);
    }

    [Fact]
    public async Task A_new_password_replaces_the_one_that_was_checked_and_keeps_this_sign_in()
    {
        var result = await _service.ChangePasswordAsync(_caller, "right", NewPassword, Ct);

        Assert.True(result.IsSuccess);
        await _users.Received(1).SetPasswordAsync(7, "new hash", "hash", 3, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Without_the_current_password_nothing_changes()
    {
        var result = await _service.ChangePasswordAsync(_caller, "wrong", NewPassword, Ct);

        Assert.Equal("password.invalid", result.Error?.Code);
        Assert.Equal(["currentPassword"], result.Error!.Problems!.Keys);
        await _users.DidNotReceiveWithAnyArgs().SetPasswordAsync(default, default!, default, default, default);
    }

    [Fact]
    public async Task The_current_password_cannot_be_guessed_here_either()
    {
        for (var i = 0; i < 5; i++)
        {
            await _service.ChangePasswordAsync(_caller, "wrong", NewPassword, Ct);
        }

        var result = await _service.ChangePasswordAsync(_caller, "right", NewPassword, Ct);

        Assert.Equal("signIn.tooManyAttempts", result.Error?.Code);
        await _users.DidNotReceiveWithAnyArgs().SetPasswordAsync(default, default!, default, default, default);
    }

    [Theory]
    [InlineData("eleven char", false)]
    [InlineData("twelve chars", true)]
    [InlineData("            ", false)]
    [InlineData(null, false)]
    public async Task A_password_has_at_least_12_characters(string? password, bool isAccepted)
    {
        var result = await _service.ChangePasswordAsync(_caller, "right", password, Ct);

        Assert.Equal(isAccepted, result.IsSuccess);
        Assert.Equal(!isAccepted, result.Error?.Problems?.ContainsKey("newPassword") ?? false);
    }

    [Theory]
    [InlineData(null, 90)]
    [InlineData(1, 1)]
    [InlineData(365, 365)]
    public async Task A_token_for_an_agent_ends_on_its_day(int? days, int expected)
    {
        var result = await _service.CreateTokenAsync(_caller, " Claude Code ", days, Ct);

        Assert.True(result.IsSuccess);
        await _tokens.Received(1).AddForAgentAsync(
            Arg.Is<AccessToken>(t => t.UserId == 7
                && t.Kind == TokenKind.Agent
                && t.Name == "Claude Code"
                && t.SecretHash == AccessToken.HashSecret(result.Value.Secret)
                && t.ExpiresAtUtc == TestUsers.Now.AddDays(expected)),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("", 90, "name")]
    [InlineData("two\nlines", 90, "name")]
    [InlineData("Claude Code", 0, "days")]
    [InlineData("Claude Code", 366, "days")]
    public async Task A_token_that_is_not_right_is_not_stored(string name, int days, string place)
    {
        var result = await _service.CreateTokenAsync(_caller, name, days, Ct);

        Assert.Equal("token.invalid", result.Error?.Code);
        Assert.Equal([place], result.Error!.Problems!.Keys);
        await _tokens.DidNotReceiveWithAnyArgs().AddForAgentAsync(default!, default);
    }

    [Fact]
    public async Task Only_an_own_token_can_be_withdrawn()
    {
        var id = Guid.NewGuid();
        _tokens.WithdrawForAgentAsync(7, id, Arg.Any<CancellationToken>()).Returns(true);

        Assert.True((await _service.WithdrawTokenAsync(_caller, id.ToString(), Ct)).IsSuccess);
        Assert.Equal("token.notFound", (await _service.WithdrawTokenAsync(_caller, Guid.NewGuid().ToString(), Ct)).Error?.Code);
        Assert.Equal("token.notFound", (await _service.WithdrawTokenAsync(_caller, "REQ-42", Ct)).Error?.Code);
        await _tokens.Received(1).WithdrawForAgentAsync(7, id, Arg.Any<CancellationToken>());
    }
}
