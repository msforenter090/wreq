using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Wreq.Infrastructure.Persistence;

namespace Wreq.IntegrationTests;

/// <summary>An in-memory SQLite database with the tables of the model. Lives as long as the connection.</summary>
public sealed class TestDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public TestDatabase()
    {
        _connection.Open();
        using var db = CreateContext();
        DatabaseSetup.CreateOrCheck(db);
    }

    public SqliteConnection Connection => _connection;

    public WreqDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<WreqDbContext>().UseSqlite(_connection).Options);

    /// <summary>Runs a query that returns one value, for checking what is stored exactly.</summary>
    public object? Scalar(string sql)
    {
        using var command = _connection.CreateCommand();
#pragma warning disable CA2100 // Test-only SQL written in the tests themselves.
        command.CommandText = sql;
#pragma warning restore CA2100
        return command.ExecuteScalar();
    }

    public void Execute(string sql)
    {
        using var command = _connection.CreateCommand();
#pragma warning disable CA2100
        command.CommandText = sql;
#pragma warning restore CA2100
        command.ExecuteNonQuery();
    }

    public void Dispose() => _connection.Dispose();
}
