using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Wreq.Infrastructure.Persistence;

namespace Wreq.IntegrationTests;

/// <summary>An in-memory SQLite database with migrations applied. Lives as long as the connection.</summary>
public sealed class TestDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    /// <param name="migration">Apply migrations up to this one only; leave out for all of them.</param>
    public TestDatabase(string? migration = null)
    {
        _connection.Open();
        MigrateTo(migration);
    }

    public SqliteConnection Connection => _connection;

    public WreqDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<WreqDbContext>().UseSqlite(_connection).Options);

    /// <summary>Migrates up or down to the given migration, or up to the latest when it is null.</summary>
    public void MigrateTo(string? migration)
    {
        using var db = CreateContext();
        db.GetService<IMigrator>().Migrate(migration);
    }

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
