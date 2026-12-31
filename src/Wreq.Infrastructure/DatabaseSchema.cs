using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Wreq.Infrastructure;

/// <summary>
/// The tables and indexes of a database, as SQLite itself describes them. Comparing two of these tells whether a database was
/// made from the current data model.
/// </summary>
internal static class DatabaseSchema
{
    /// <summary>One entry for each table and index: to which table it belongs, and how it was made.</summary>
    public static async Task<IReadOnlyList<(string Table, string Sql)>> ReadAsync(SqliteConnection connection, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();

        // What SQLite makes for itself (sqlite_...) is no part of the data model.
        command.CommandText =
            """
            SELECT tbl_name, sql FROM sqlite_master
            WHERE name NOT LIKE 'sqlite\_%' ESCAPE '\' AND sql IS NOT NULL
            ORDER BY type, name
            """;
        var schema = new List<(string, string)>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            schema.Add((reader.GetString(0), reader.GetString(1)));
        }

        return schema;
    }

    /// <summary>What a new database looks like. Found out by making one in memory.</summary>
    public static async Task<IReadOnlyList<(string Table, string Sql)>> ReadExpectedAsync(WreqDbContext db, CancellationToken ct)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(ct);
        await CreateAsync(connection, db, ct);
        return await ReadAsync(connection, ct);
    }

    public static async Task CreateAsync(SqliteConnection connection, WreqDbContext db, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = db.Database.GenerateCreateScript();
        await command.ExecuteNonQueryAsync(ct);
    }
}
