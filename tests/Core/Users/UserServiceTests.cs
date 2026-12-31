using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Wreq.Core.Users;

namespace Wreq.Core.Tests.Users;

public sealed class UserServiceTests
{
    private const string Password = "correct horse battery";

    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly IPasswordHasher _hasher = Substitute.For<IPasswordHasher>();
    private readonly UserService _service;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public UserServiceTests()
    {
        _service = new UserService(_users, _hasher, new FakeTimeProvider(TestUsers.Now));
        _hasher.Hash(Password).Returns("hash");
        _users.AddAsync(default!, default).ReturnsForAnyArgs(true);
    }

    [Fact]
    public async Task A_new_user_is_active_and_stored_with_the_hash_of_the_password()
    {
        var result = await _service.AddAsync("Ana@Example.org", "Ana", Password, Ct);

        Assert.True(result.IsSuccess);
        await _users.Received(1).AddAsync(
            Arg.Is<User>(u => u.Email == "Ana@Example.org"
                && u.EmailKey == "ana@example.org"
                && u.PasswordHash == "hash"
                && u.IsActive
                && u.CreatedAtUtc == TestUsers.Now),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("", "Ana", Password, "email")]
    [InlineData("Ana", "ana@example.org", Password, "email")]
    [InlineData("ana@", "Ana", Password, "email")]
    [InlineData("a b@example.org", "Ana", Password, "email")]
    [InlineData("ana@example.org", "", Password, "name")]
    [InlineData("ana@example.org", "Ana", "too short", "password")]
    public async Task A_user_that_is_not_right_is_not_stored(string email, string name, string password, string place)
    {
        var result = await _service.AddAsync(email, name, password, Ct);

        Assert.Equal("user.invalid", result.Error?.Code);
        Assert.Equal([place], result.Error!.Problems!.Keys);
        await _users.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task An_email_address_belongs_to_one_user()
    {
        _users.AddAsync(default!, default).ReturnsForAnyArgs(false);

        Assert.Equal("user.emailTaken", (await _service.AddAsync("ana@example.org", "Ana", Password, Ct)).Error?.Code);
    }

    [Fact]
    public async Task Another_password_from_a_command_ends_every_sign_in()
    {
        _users.FindByEmailAsync("ana@example.org", Arg.Any<CancellationToken>()).Returns(TestUsers.User());

        Assert.True((await _service.SetPasswordAsync("ANA@example.org", Password, Ct)).IsSuccess);

        await _users.Received(1).SetPasswordAsync(7, "hash", null, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Nothing_is_changed_for_an_address_without_a_user()
    {
        Assert.Equal("user.notFound", (await _service.SetPasswordAsync("nobody@example.org", Password, Ct)).Error?.Code);
        Assert.Equal("user.notFound", (await _service.SetActiveAsync("nobody@example.org", false, Ct)).Error?.Code);

        await _users.DidNotReceiveWithAnyArgs().SetPasswordAsync(default, default!, default, default, default);
        await _users.DidNotReceiveWithAnyArgs().SetActiveAsync(default, default, default);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_user_is_made_active_or_inactive(bool isActive)
    {
        _users.FindByEmailAsync("ana@example.org", Arg.Any<CancellationToken>()).Returns(TestUsers.User());

        Assert.True((await _service.SetActiveAsync("ana@example.org", isActive, Ct)).IsSuccess);

        await _users.Received(1).SetActiveAsync(7, isActive, Arg.Any<CancellationToken>());
    }
}
