using NSubstitute;
using Wreq.Core.Common;
using Wreq.Core.Users;

namespace Wreq.Core.Tests.Users;

/// <summary>AccountService with mocked data providers and password hasher: what it asks them to do, and how often.</summary>
public class AccountServiceTests
{
    private const string Password = "correct horse battery";
    private static readonly StoredUser Ana = new(TestUser.Reference.Id, "Ana Author", "ana@example.com", "hash", true, FixedClock.Default.UtcDateTime);

    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly ITokenRepository _tokens = Substitute.For<ITokenRepository>();
    private readonly IPasswordHasher _passwords = Substitute.For<IPasswordHasher>();
    private readonly FixedClock _clock = new();
    private readonly AccountService _service;

    public AccountServiceTests()
    {
        _service = new AccountService(_users, _tokens, _passwords, new SignInAttempts(_clock), _clock);
        _passwords.Verify("hash", Password).Returns(true);
        _passwords.Hash("a new password").Returns("new hash");
        _tokens.TryAddSignInAsync(Arg.Any<StoredToken>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        UserIs(Ana);
    }

    private DateTime Now => _clock.Now.UtcDateTime;

    private void UserIs(StoredUser user)
    {
        _users.FindByEmailAsync("ana@example.com", Arg.Any<CancellationToken>()).Returns(user);
        _users.FindAsync(Ana.Id, Arg.Any<CancellationToken>()).Returns(user);
    }

    private StoredToken TokenIs(string secret, TokenKind kind, DateTime? lastUsed, DateTime expires, StoredUser? user = null)
    {
        var token = new StoredToken(Guid.NewGuid(), Ana.Id, kind, null, TokenSecret.Hash(secret), Now.AddDays(-1), lastUsed, expires);
        _tokens.FindAsync(TokenSecret.Hash(secret), Arg.Any<CancellationToken>()).Returns((token, user ?? Ana));
        return token;
    }

    [Fact]
    public async Task Sign_in_stores_only_the_hash_of_the_token_it_gives_out()
    {
        var signIn = (await _service.SignInAsync(" Ana@Example.com ", Password)).Value!;

        Assert.StartsWith("wreq_", signIn.Token, StringComparison.Ordinal);
        Assert.Equal((Now.AddDays(14), Ana.Reference), (signIn.ExpiresAtUtc, signIn.User));
        await _tokens.Received(1).TryAddSignInAsync(
            Arg.Is<StoredToken>(t => t.UserId == Ana.Id && t.Kind == TokenKind.SignIn && t.Hash == TokenSecret.Hash(signIn.Token) && t.Hash != signIn.Token &&
                t.ExpiresAtUtc == signIn.ExpiresAtUtc),
            "hash",
            Arg.Any<CancellationToken>());
        Assert.Single(_tokens.ReceivedCalls());
        Assert.NotEqual(signIn.Token, (await _service.SignInAsync("ana@example.com", Password)).Value!.Token);
    }

    // AC-100
    [Fact]
    public async Task Wrong_password_unknown_address_and_inactive_user_give_the_same_answer()
    {
        var wrong = await _service.SignInAsync("ana@example.com", "wrong");
        var unknown = await _service.SignInAsync("nobody@example.com", "wrong");
        UserIs(Ana with { IsActive = false });
        var inactive = await _service.SignInAsync("ana@example.com", Password);

        Assert.Equal((ErrorKind.Unauthorized, "signIn.failed"), (wrong.Error!.Kind, wrong.Error.Code));
        Assert.Equal(wrong.Error, unknown.Error);
        Assert.Equal(wrong.Error, inactive.Error);
        _passwords.Received(1).Hash("wrong"); // the same work for an address nobody has, so that it takes as long
        Assert.Empty(_tokens.ReceivedCalls());
    }

    // AC-101
    [Fact]
    public async Task After_five_wrong_passwords_even_the_right_one_has_to_wait()
    {
        for (var i = 0; i < 5; i++)
        {
            await _service.SignInAsync("ana@example.com", "wrong");
        }

        var result = await _service.SignInAsync("ANA@example.com", Password);

        Assert.Equal((ErrorKind.TooManyRequests, "signIn.tooManyAttempts"), (result.Error!.Kind, result.Error.Code));
        _passwords.DidNotReceive().Verify("hash", Password);

        _clock.Now += TimeSpan.FromMinutes(1);
        Assert.True((await _service.SignInAsync("ana@example.com", Password)).IsSuccess);
    }

    [Fact]
    public async Task Sign_in_fails_when_the_password_was_changed_in_the_meantime()
    {
        _tokens.TryAddSignInAsync(Arg.Any<StoredToken>(), "hash", Arg.Any<CancellationToken>()).Returns(false);

        Assert.Equal("signIn.failed", (await _service.SignInAsync("ana@example.com", Password)).Error!.Code);
    }

    [Theory]
    [InlineData(null, null, "email,password")]
    [InlineData(" ", "x", "email")]
    [InlineData("ana@example.com", "", "password")]
    public async Task Sign_in_without_both_values_looks_nobody_up(string? email, string? password, string paths)
    {
        var result = await _service.SignInAsync(email, password);

        Assert.Equal(paths, string.Join(',', result.Error!.Details!.Select(d => d.Path)));
        Assert.Empty(_users.ReceivedCalls());
    }

    [Fact]
    public async Task Huge_values_are_refused_before_anything_is_done_with_them()
    {
        var result = await _service.SignInAsync(new string('a', 321), new string('b', 1001));

        Assert.Equal(["email", "password"], result.Error!.Details!.Select(d => d.Path));
        Assert.Empty(_passwords.ReceivedCalls());
    }

    // AC-95
    [Fact]
    public async Task Using_a_sign_in_makes_it_last_14_days_from_now_but_is_written_only_every_few_minutes()
    {
        var token = TokenIs("s", TokenKind.SignIn, Now.AddMinutes(-4), Now.AddDays(1));
        Assert.Equal(new SignedInUser(Ana.Reference, token.Id, TokenKind.SignIn), await _service.AuthenticateAsync("s"));
        await _tokens.DidNotReceive().SetUsedAsync(Arg.Any<Guid>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());

        _clock.Now += TimeSpan.FromMinutes(1);
        await _service.AuthenticateAsync("s");
        await _tokens.Received(1).SetUsedAsync(token.Id, Now, Now.AddDays(14), Arg.Any<CancellationToken>());
    }

    // AC-99
    [Fact]
    public async Task Using_the_token_of_an_agent_does_not_make_it_last_longer()
    {
        var token = TokenIs("a", TokenKind.Agent, null, Now.AddDays(3));

        Assert.Equal(TokenKind.Agent, (await _service.AuthenticateAsync("a"))!.Kind);

        await _tokens.Received(1).SetUsedAsync(token.Id, Now, Now.AddDays(3), Arg.Any<CancellationToken>());
    }

    // AC-93, AC-95, AC-99
    [Fact]
    public async Task Unknown_and_ended_tokens_and_those_of_an_inactive_user_are_nobody()
    {
        TokenIs("ended", TokenKind.SignIn, Now.AddDays(-14), Now);
        TokenIs("agent", TokenKind.Agent, null, Now);
        TokenIs("inactive", TokenKind.SignIn, Now, Now.AddDays(1), Ana with { IsActive = false });

        foreach (var token in new[] { "unknown", "ended", "agent", "inactive" })
        {
            Assert.Null(await _service.AuthenticateAsync(token));
        }

        await _tokens.DidNotReceive().SetUsedAsync(Arg.Any<Guid>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Sign_out_removes_the_token_of_this_request_only()
    {
        var token = Guid.NewGuid();

        await _service.SignOutAsync(new SignedInUser(Ana.Reference, token, TokenKind.SignIn));

        await _tokens.Received(1).RemoveAsync(Ana.Id, TokenKind.SignIn, token, Arg.Any<CancellationToken>());
        Assert.Single(_tokens.ReceivedCalls());
    }

    [Fact]
    public async Task Change_password_checks_the_current_one_and_stores_the_hash_of_the_new_one()
    {
        Assert.True((await _service.ChangePasswordAsync(Ana.Id, Password, "a new password")).IsSuccess);

        await _users.Received(1).SetPasswordAsync(Ana.Id, "new hash", Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("wrong", "a new password", "currentPassword")]
    [InlineData(Password, "too short", "newPassword")]
    [InlineData(null, null, "currentPassword,newPassword")]
    public async Task Change_password_says_which_of_the_two_is_wrong(string? current, string? next, string paths)
    {
        var result = await _service.ChangePasswordAsync(Ana.Id, current, next);

        Assert.Equal((ErrorKind.Validation, paths), (result.Error!.Kind, string.Join(',', result.Error.Details!.Select(d => d.Path))));
        await _users.DidNotReceive().SetPasswordAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // AC-101
    [Fact]
    public async Task Guessing_the_current_password_is_limited_like_signing_in()
    {
        for (var i = 0; i < 5; i++)
        {
            await _service.ChangePasswordAsync(Ana.Id, "wrong", "a new password");
        }

        Assert.Equal("signIn.tooManyAttempts", (await _service.ChangePasswordAsync(Ana.Id, Password, "a new password")).Error!.Code);
        Assert.Equal("signIn.tooManyAttempts", (await _service.SignInAsync("ana@example.com", Password)).Error!.Code);
    }

    [Theory]
    [InlineData(null, 90)]
    [InlineData(1, 1)]
    [InlineData(365, 365)]
    public async Task Token_for_an_agent_ends_after_the_given_days_or_90(int? days, int expected)
    {
        var created = (await _service.CreateAgentTokenAsync(Ana.Id, " Claude Code ", days)).Value!;

        Assert.Equal(("Claude Code", Now.AddDays(expected)), (created.Token.Name, created.Token.ExpiresAtUtc));
        await _tokens.Received(1).AddAgentTokenAsync(
            new StoredToken(created.Token.Id, Ana.Id, TokenKind.Agent, "Claude Code", TokenSecret.Hash(created.Secret), Now, null, Now.AddDays(expected)),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("", 90, "name")]
    [InlineData("x", 0, "days")]
    [InlineData("x", 366, "days")]
    public async Task Token_for_an_agent_needs_a_name_and_an_end(string name, int days, string path)
    {
        var result = await _service.CreateAgentTokenAsync(Ana.Id, name, days);

        Assert.Equal(path, Assert.Single(result.Error!.Details!).Path);
        Assert.Empty(_tokens.ReceivedCalls());
    }

    // AC-98
    [Fact]
    public async Task Withdraw_removes_only_a_token_for_an_agent_of_this_user()
    {
        var id = Guid.NewGuid();
        _tokens.RemoveAsync(Ana.Id, TokenKind.Agent, id, Arg.Any<CancellationToken>()).Returns(true);

        Assert.True((await _service.WithdrawAgentTokenAsync(Ana.Id, id)).IsSuccess);
        Assert.Equal(ErrorKind.NotFound, (await _service.WithdrawAgentTokenAsync(Ana.Id, Guid.NewGuid())).Error!.Kind);
    }
}
