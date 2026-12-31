namespace Wreq.Integration.Tests.Users;

public sealed class UserCommandTests : IDisposable
{
    private readonly Database _database = new();

    [Fact]
    public async Task A_user_is_added_only_once()
    {
        await _database.AddUserAsync("ana@example.org", "Ana");

        // No password is typed for nothing: the test would fail if it was asked for.
        var (code, _, error) = await _database.RunAsync(["add-user", "ANA@example.org", "Ana"]);

        Assert.Equal(1, code);
        Assert.Contains("already a user", error);
        Assert.Equal(1, await _database.ExecuteAsync("SELECT COUNT(*) FROM Users"));
    }

    [Fact]
    public async Task Two_commands_at_the_same_moment_add_one_user()
    {
        await _database.AddUserAsync("ben@example.org", "Ben");

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Task.Run(() =>
            _database.RunAsync(["add-user", "ana@example.org", $"Ana {i}"], Database.Password, Database.Password))));

        Assert.Equal([0, 1, 1, 1], results.Select(r => r.Code).Order());
        Assert.Equal(2, await _database.ExecuteAsync("SELECT COUNT(*) FROM Users"));
    }

    [Fact]
    public async Task A_typing_mistake_in_the_password_is_noticed()
    {
        var (code, _, error) = await _database.RunAsync(
            ["add-user", "ana@example.org", "Ana"], Database.Password, Database.Password + "x");

        Assert.Equal(1, code);
        Assert.Contains("not the same", error);
        Assert.Equal(0, await _database.ExecuteAsync("SELECT COUNT(*) FROM Users"));
    }

    [Theory]
    [InlineData("set-password")]
    [InlineData("deactivate-user")]
    [InlineData("activate-user")]
    public async Task An_address_without_a_user_is_said(string command)
    {
        var (code, _, error) = await _database.RunAsync([command, "nobody@example.org"]);

        Assert.Equal(1, code);
        Assert.Contains("There is no user", error);
    }

    [Theory]
    [InlineData("no-such-command")]
    [InlineData("add-user", "ana@example.org")]
    [InlineData("add-user", "ana@example.org", "Ana", "Lovelace")]
    public async Task A_command_used_wrongly_shows_how_it_is_used(params string[] command)
    {
        var (code, _, error) = await _database.RunAsync(command);

        Assert.Equal(2, code);
        Assert.Contains("add-user <email> <name>", error);
        Assert.False(File.Exists(_database.Path));
    }

    // AC-96, without the examples
    [Fact]
    public async Task Users_and_tokens_are_taken_over_into_a_database_that_was_made_again()
    {
        string signIn, agent;
        await _database.AddUserAsync("ana@example.org", "Ana");
        await using (var server = new WreqServer(_database))
        {
            signIn = await server.SignInAsync("ana@example.org");
            agent = await server.CreateAgentTokenAsync(signIn);
        }

        await _database.ExecuteAsync("CREATE TABLE Another (Id INTEGER)");
        var older = _database.PathOf("older.db");
        File.Move(_database.Path, older);

        var (code, output, error) = await _database.RunAsync(["copy-users", older]);

        Assert.True(code == 0, error);
        Assert.Contains("1 users were copied", output);
        await using (var server = new WreqServer(_database))
        {
            Assert.True(await server.AcceptsAsync(signIn));
            Assert.True(await server.AcceptsAsync(agent));
            await server.SignInAsync("ana@example.org");
        }
    }

    [Fact]
    public async Task Users_with_other_tables_are_not_copied()
    {
        await _database.AddUserAsync("ana@example.org", "Ana");
        await _database.ExecuteAsync("ALTER TABLE Users ADD COLUMN Nickname TEXT");
        var older = _database.PathOf("older.db");
        File.Move(_database.Path, older);

        var (code, _, error) = await _database.RunAsync(["copy-users", older]);

        Assert.Equal(1, code);
        Assert.Contains("add-user", error);
        Assert.Equal(0, await _database.ExecuteAsync("SELECT COUNT(*) FROM Users"));
    }

    [Fact]
    public async Task Users_are_not_mixed_with_those_that_are_there()
    {
        await _database.AddUserAsync("ana@example.org", "Ana");
        var older = _database.PathOf("older.db");
        File.Copy(_database.Path, older);

        var (code, _, error) = await _database.RunAsync(["copy-users", older]);

        Assert.Equal(1, code);
        Assert.Contains("already has users", error);
    }

    [Fact]
    public async Task An_older_database_that_is_not_there_is_not_made()
    {
        var (code, _, error) = await _database.RunAsync(["copy-users", _database.PathOf("older.db")]);

        Assert.Equal(1, code);
        Assert.Contains("There is no file", error);
        Assert.False(File.Exists(_database.PathOf("older.db")));
    }

    public void Dispose() => _database.Dispose();
}
