using Microsoft.Extensions.DependencyInjection;
using Wreq.Api.Commands;
using Wreq.Core;
using Wreq.Core.Users;
using Wreq.Infrastructure;
using Wreq.Infrastructure.Persistence;

namespace Wreq.IntegrationTests;

/// <summary>The commands that look after the users, with the real services and real SQLite files. The hash is a quick one.</summary>
public sealed class UserCommandTests : IDisposable
{
    private const string Password = "correct horse battery";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"wreq-users-{Guid.NewGuid():N}");
    private readonly List<ServiceProvider> _databases = [];
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private readonly ServiceProvider _services;

    public UserCommandTests()
    {
        Directory.CreateDirectory(_folder);
        _services = Database("wreq.db");
    }

    public void Dispose()
    {
        _databases.ForEach(d => d.Dispose());
        _output.Dispose();
        _error.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private sealed class QuickHasher : IPasswordHasher
    {
        public string Hash(string password) => $"hash of {password}";

        public bool Verify(string hash, string password) => hash == Hash(password);
    }

    private ServiceProvider Database(string file)
    {
        var services = new ServiceCollection()
            .AddWreqCore()
            .AddWreqInfrastructure($"Data Source={Path.Combine(_folder, file)};Pooling=False")
            .AddSingleton<ICurrentUser>(new FixedCurrentUser(SeedUser.Reference))
            .AddSingleton<IPasswordHasher, QuickHasher>()
            .BuildServiceProvider();
        _databases.Add(services);
        using var scope = services.CreateScope();
        DatabaseSetup.CreateOrCheck(scope.ServiceProvider.GetRequiredService<WreqDbContext>());
        return services;
    }

    private Task<int?> RunAsync(string[] args, params string?[] passwords) => RunAsync(_services, args, passwords);

    private Task<int?> RunAsync(IServiceProvider services, string[] args, params string?[] passwords)
    {
        var answers = new Queue<string?>(passwords);
        return UserCommands.RunAsync(services, args, _ => answers.Dequeue(), _output, _error);
    }

    private static async Task<bool> SignInAsync(IServiceProvider services, string password, Action<SignIn>? then = null)
    {
        using var scope = services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<IAccountService>().SignInAsync("ana@example.com", password);
        if (result.IsSuccess)
        {
            then?.Invoke(result.Value!);
        }

        return result.IsSuccess;
    }

    [Fact]
    public async Task Added_user_can_sign_in_until_made_inactive()
    {
        Assert.Equal(0, await RunAsync(["add-user", "Ana@example.com", "Ana"], Password, Password));
        Assert.Contains("Ana can sign in now.", _output.ToString(), StringComparison.Ordinal);
        Assert.True(await SignInAsync(_services, Password));

        Assert.Equal(0, await RunAsync(["deactivate-user", "ana@example.com"]));
        Assert.False(await SignInAsync(_services, Password));

        Assert.Equal(0, await RunAsync(["activate-user", "ana@example.com"]));
        Assert.True(await SignInAsync(_services, Password));
    }

    [Fact]
    public async Task New_password_replaces_the_old_one()
    {
        await RunAsync(["add-user", "ana@example.com", "Ana"], Password, Password);

        Assert.Equal(0, await RunAsync(["set-password", "ana@example.com"], "another password", "another password"));

        Assert.False(await SignInAsync(_services, Password));
        Assert.True(await SignInAsync(_services, "another password"));
    }

    [Theory]
    [InlineData(Password, "Correct horse battery", "The two passwords are not the same.")]
    [InlineData(null, null, "Nothing was changed.")]
    [InlineData("too short", "too short", "password: Must have 12 to 1000 characters.")]
    public async Task Without_a_good_password_nobody_is_added(string? first, string? second, string message)
    {
        Assert.Equal(1, await RunAsync(["add-user", "ana@example.com", "Ana"], first, second));

        Assert.Contains(message, _error.ToString(), StringComparison.Ordinal);
        Assert.Equal(1, await RunAsync(["deactivate-user", "ana@example.com"]));
        Assert.Contains("There is no user with the email address ana@example.com.", _error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("add-user")]
    [InlineData("add-user ana@example.com")]
    [InlineData("set-password")]
    [InlineData("seed-data x.yaml")]
    public async Task Other_commands_are_left_to_the_seed_commands_which_print_the_usage(string args) =>
        Assert.Null(await RunAsync(args.Split(' ')));

    // AC-96
    [Fact]
    public async Task Users_with_their_tokens_can_be_taken_over_into_a_new_database()
    {
        await RunAsync(["add-user", "ana@example.com", "Ana"], Password, Password);
        SignIn? earlier = null;
        await SignInAsync(_services, Password, s => earlier = s);
        var copy = Database("new.db");

        Assert.Equal(0, await RunAsync(copy, ["copy-users", Path.Combine(_folder, "wreq.db")]));

        Assert.Contains("Copied 1 user", _output.ToString(), StringComparison.Ordinal);
        using var scope = copy.CreateScope();
        Assert.Equal(earlier!.User, (await scope.ServiceProvider.GetRequiredService<IAccountService>().AuthenticateAsync(earlier.Token))?.User);
        Assert.True(await SignInAsync(copy, Password));
        Assert.Equal(1, await RunAsync(copy, ["copy-users", Path.Combine(_folder, "wreq.db")])); // it has users now
    }

    // AC-96
    [Fact]
    public async Task Users_stored_in_another_way_are_not_taken_over()
    {
        await RunAsync(["add-user", "ana@example.com", "Ana"], Password, Password);
        using (var scope = _services.CreateScope())
        {
            await Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.ExecuteSqlRawAsync(
                scope.ServiceProvider.GetRequiredService<WreqDbContext>().Database, "ALTER TABLE Users ADD COLUMN Phone TEXT");
        }

        var copy = Database("new.db");

        Assert.Equal(0, await RunAsync(copy, ["copy-users", Path.Combine(_folder, "wreq.db")]));

        Assert.Contains("No users copied", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("add-user <email>", _output.ToString(), StringComparison.Ordinal);
        Assert.False(await SignInAsync(copy, Password));
    }

    [Fact]
    public async Task Copying_from_a_file_that_is_not_there_makes_no_file()
    {
        var missing = Path.Combine(_folder, "missing.db");

        Assert.Equal(1, await RunAsync(["copy-users", missing]));

        Assert.False(File.Exists(missing));
    }
}
