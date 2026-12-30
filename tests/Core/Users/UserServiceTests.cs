using NSubstitute;
using Wreq.Core.Common;
using Wreq.Core.Users;

namespace Wreq.Core.Tests.Users;

/// <summary>UserService with a mocked data provider and password hasher: what it asks them to do, and how often.</summary>
public class UserServiceTests
{
    private const string Password = "correct horse battery";
    private static readonly StoredUser Ana = new(TestUser.Reference.Id, "Ana Author", "ana@example.com", "hash", true, FixedClock.Default.UtcDateTime);

    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly IPasswordHasher _passwords = Substitute.For<IPasswordHasher>();
    private readonly UserService _service;

    public UserServiceTests()
    {
        _service = new UserService(_users, _passwords, new FixedClock());
        _passwords.Hash(Password).Returns("new hash");
        _users.TryAddAsync(Arg.Any<StoredUser>(), Arg.Any<CancellationToken>()).Returns(true);
        _users.FindByEmailAsync("ana@example.com", Arg.Any<CancellationToken>()).Returns(Ana);
    }

    [Fact]
    public async Task Add_stores_the_hash_of_the_password_and_the_address_in_lower_case()
    {
        var added = (await _service.AddAsync(new NewUser(" Ben@Example.COM", " Ben ", Password))).Value!;

        await _users.Received(1).TryAddAsync(
            new StoredUser(added.Id, "Ben", "ben@example.com", "new hash", true, FixedClock.Default.UtcDateTime), Arg.Any<CancellationToken>());
        Assert.Equal("Ben", added.Name);
    }

    [Theory]
    [InlineData("", "", "", "email,name,password")]
    [InlineData("ben", "Ben", Password, "email")]
    [InlineData("@example.com", "Ben", Password, "email")]
    [InlineData("ben@example@com", "Ben", Password, "email")]
    [InlineData("b en@example.com", "Ben", Password, "email")]
    [InlineData("ben@example.com", "Ben", "11 letters.", "password")]
    public async Task Add_with_invalid_values_stores_nothing(string email, string name, string password, string paths)
    {
        var result = await _service.AddAsync(new NewUser(email, name, password));

        Assert.Equal(paths, string.Join(',', result.Error!.Details!.Select(d => d.Path)));
        Assert.Empty(_users.ReceivedCalls());
        Assert.Empty(_passwords.ReceivedCalls());
    }

    [Fact]
    public async Task Add_with_a_taken_address_is_a_conflict()
    {
        _users.TryAddAsync(Arg.Any<StoredUser>(), Arg.Any<CancellationToken>()).Returns(false);

        Assert.Equal("user.emailTaken", (await _service.AddAsync(new NewUser("ana@example.com", "Ana", Password))).Error!.Code);
    }

    [Fact]
    public async Task Set_password_and_set_active_find_the_user_by_address_in_any_case()
    {
        Assert.Equal(Ana.Reference, (await _service.SetPasswordAsync("ANA@example.com", Password)).Value);
        Assert.Equal(Ana.Reference, (await _service.SetActiveAsync("ANA@example.com", false)).Value);

        await _users.Received(1).SetPasswordAsync(Ana.Id, "new hash", Arg.Any<CancellationToken>());
        await _users.Received(1).SetActiveAsync(Ana.Id, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Unknown_address_changes_nothing()
    {
        Assert.Equal(ErrorKind.NotFound, (await _service.SetPasswordAsync("ben@example.com", Password)).Error!.Kind);
        Assert.Equal(ErrorKind.NotFound, (await _service.SetActiveAsync("ben@example.com", true)).Error!.Kind);

        await _users.DidNotReceive().SetPasswordAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _users.DidNotReceive().SetActiveAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }
}
