using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Wreq.Core.Users;

namespace Wreq.Core.Tests.Users;

public sealed class SignInServiceTests
{
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly IAccessTokenRepository _tokens = Substitute.For<IAccessTokenRepository>();
    private readonly IPasswordHasher _hasher = Substitute.For<IPasswordHasher>();
    private readonly FakeTimeProvider _time = new(TestUsers.Now);
    private readonly SignInService _service;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public SignInServiceTests()
    {
        _service = new SignInService(_users, _tokens, _hasher, new SignInThrottle(_time), _time);
        _users.FindByEmailAsync("ana@example.org", Arg.Any<CancellationToken>()).Returns(TestUsers.User());
        _hasher.Verify("hash", "right").Returns(true);
        _tokens.AddSignInAsync(default!, default!, default).ReturnsForAnyArgs(true);
    }

    [Fact]
    public async Task Signing_in_stores_only_the_hash_of_the_new_token()
    {
        var result = await _service.SignInAsync(" ANA@example.org ", "right", Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(TestUsers.Now.AddDays(14), result.Value.ExpiresAtUtc);
        await _tokens.Received(1).AddSignInAsync(
            Arg.Is<AccessToken>(t => t.UserId == 7
                && t.Kind == TokenKind.SignIn
                && t.SecretHash == AccessToken.HashSecret(result.Value.Secret)
                && t.SecretHash != result.Value.Secret
                && t.ExpiresAtUtc == TestUsers.Now.AddDays(14)),
            "hash",
            Arg.Any<CancellationToken>());
    }

    // AC-100
    [Fact]
    public async Task Every_refused_sign_in_gets_the_same_answer_after_the_same_work()
    {
        _users.FindByEmailAsync("ben@example.org", Arg.Any<CancellationToken>()).Returns(TestUsers.User(isActive: false));

        var wrongPassword = await _service.SignInAsync("ana@example.org", "wrong", Ct);
        var unknown = await _service.SignInAsync("nobody@example.org", "right", Ct);
        var inactive = await _service.SignInAsync("ben@example.org", "right", Ct);

        Assert.Equal("signIn.failed", wrongPassword.Error?.Code);
        Assert.Equal(wrongPassword.Error, unknown.Error);
        Assert.Equal(wrongPassword.Error, inactive.Error);
        _hasher.Received(1).Verify("hash", "wrong");
        _hasher.Received(1).Verify(null, "right");
        _hasher.Received(1).Verify("hash", "right");
        await _tokens.DidNotReceiveWithAnyArgs().AddSignInAsync(default!, default!, default);
    }

    [Fact]
    public async Task A_password_that_is_replaced_while_it_is_checked_does_not_sign_in()
    {
        _tokens.AddSignInAsync(default!, default!, default).ReturnsForAnyArgs(false);

        var result = await _service.SignInAsync("ana@example.org", "right", Ct);

        Assert.Equal("signIn.failed", result.Error?.Code);
    }

    [Fact]
    public async Task An_incomplete_sign_in_names_everything_that_is_missing()
    {
        var result = await _service.SignInAsync(" ", null, Ct);

        Assert.Equal("signIn.invalid", result.Error?.Code);
        Assert.Equal(["email", "password"], result.Error!.Problems!.Keys.Order());
        await _users.DidNotReceiveWithAnyArgs().FindByEmailAsync(default!, default);
    }

    // AC-101
    [Fact]
    public async Task After_five_wrong_passwords_the_right_one_has_to_wait_a_minute()
    {
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal("signIn.failed", (await _service.SignInAsync("ana@example.org", "wrong", Ct)).Error?.Code);
        }

        Assert.Equal("signIn.tooManyAttempts", (await _service.SignInAsync("ANA@example.org", "right", Ct)).Error?.Code);
        _time.Advance(TimeSpan.FromSeconds(59));
        Assert.Equal("signIn.tooManyAttempts", (await _service.SignInAsync("ana@example.org", "right", Ct)).Error?.Code);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.True((await _service.SignInAsync("ana@example.org", "right", Ct)).IsSuccess);
    }

    // AC-101
    [Fact]
    public async Task An_unknown_address_has_to_wait_as_well_and_others_do_not()
    {
        for (var i = 0; i < 5; i++)
        {
            await _service.SignInAsync("nobody@example.org", "wrong", Ct);
        }

        Assert.Equal("signIn.tooManyAttempts", (await _service.SignInAsync("nobody@example.org", "x", Ct)).Error?.Code);
        Assert.True((await _service.SignInAsync("ana@example.org", "right", Ct)).IsSuccess);
    }

    [Fact]
    public async Task The_right_password_starts_the_count_again()
    {
        for (var i = 0; i < 3; i++)
        {
            for (var wrong = 0; wrong < 4; wrong++)
            {
                await _service.SignInAsync("ana@example.org", "wrong", Ct);
            }

            Assert.True((await _service.SignInAsync("ana@example.org", "right", Ct)).IsSuccess);
        }
    }

    [Fact]
    public void Attempts_at_the_same_moment_are_counted_before_they_are_checked()
    {
        var throttle = new SignInThrottle(_time);
        var let = 0;

        Parallel.For(0, 100, _ =>
        {
            if (throttle.TryBegin("ana@example.org"))
            {
                Interlocked.Increment(ref let);
            }
        });

        Assert.Equal(5, let);
    }

    [Fact]
    public async Task Using_a_sign_in_makes_it_last_longer()
    {
        var caller = TestUsers.Caller(lastUsed: TestUsers.Now.AddDays(-1), expires: TestUsers.Now.AddDays(13));
        _tokens.FindValidAsync(AccessToken.HashSecret("t"), TestUsers.Now, Arg.Any<CancellationToken>()).Returns(caller);

        Assert.Same(caller, await _service.AuthenticateAsync("t", Ct));

        await _tokens.Received(1).RecordUseAsync(3, TestUsers.Now, TestUsers.Now.AddDays(14), Arg.Any<CancellationToken>());
    }

    // AC-99
    [Fact]
    public async Task Using_the_token_of_an_agent_does_not_make_it_last_longer()
    {
        var expires = TestUsers.Now.AddDays(5);
        _tokens.FindValidAsync(default!, default, default).ReturnsForAnyArgs(TestUsers.Caller(TokenKind.Agent, null, expires));

        await _service.AuthenticateAsync("t", Ct);

        await _tokens.Received(1).RecordUseAsync(3, TestUsers.Now, expires, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_use_right_after_the_last_one_writes_nothing()
    {
        var caller = TestUsers.Caller(lastUsed: TestUsers.Now.AddSeconds(-59));
        _tokens.FindValidAsync(default!, default, default).ReturnsForAnyArgs(caller);

        Assert.NotNull(await _service.AuthenticateAsync("t", Ct));

        await _tokens.DidNotReceiveWithAnyArgs().RecordUseAsync(default, default, default, default);
    }

    [Fact]
    public async Task Signing_out_ends_this_sign_in()
    {
        await _service.SignOutAsync(TestUsers.Caller(), Ct);

        await _tokens.Received(1).EndSignInAsync(3, Arg.Any<CancellationToken>());
    }
}
