using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Wreq.Infrastructure.Persistence;

namespace Wreq.IntegrationTests;

/// <summary>An in-memory SQLite database with all migrations applied. Lives as long as the connection.</summary>
public sealed class TestDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public TestDatabase()
    {
        _connection.Open();
        using var db = CreateContext();
        db.Database.Migrate();
    }

    public WreqDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<WreqDbContext>().UseSqlite(_connection).Options);

    public void Dispose() => _connection.Dispose();
}
