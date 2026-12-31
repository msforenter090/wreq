using Microsoft.Data.Sqlite;
using Wreq.Api.Commands;

namespace Wreq.Integration.Tests;

/// <summary>A folder with a database of its own for one test, and the commands that work on it.</summary>
public sealed class Database : IDisposable
{
    public const string Password = "correct horse battery";

    private readonly string _folder = Directory.CreateTempSubdirectory("wreq-test-").FullName;

    public string Path => PathOf("test.db");

    // Without a pool, the file is free as soon as nobody uses it.
    public string ConnectionString => $"Data Source={Path};Pooling=False";

    public string PathOf(string name) => System.IO.Path.Combine(_folder, name);

    public async Task<(int Code, string Out, string Error)> RunAsync(string[] command, params string[] passwords)
    {
        var terminal = new TestTerminal(passwords);
        var code = await CommandLine.RunAsync(
            [.. command, $"--ConnectionStrings:Wreq={ConnectionString}"], terminal, TestContext.Current.CancellationToken);
        return (code, terminal.Out.ToString()!, terminal.Error.ToString()!);
    }

    public async Task AddUserAsync(string email, string name)
    {
        var (code, _, error) = await RunAsync(["add-user", email, name], Password, Password);
        Assert.True(code == 0, error);
    }

    public async Task<long> ExecuteAsync(string sql, string? path = null)
    {
        await using var connection = new SqliteConnection($"Data Source={path ?? Path};Pooling=False");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private sealed class TestTerminal(string[] passwords) : ITerminal
    {
        private readonly Queue<string> _passwords = new(passwords);

        public TextWriter Out { get; } = new StringWriter();

        public TextWriter Error { get; } = new StringWriter();

        public bool IsInteractive => true;

        public string? AskPassword(string question) => _passwords.Dequeue();
    }
}
