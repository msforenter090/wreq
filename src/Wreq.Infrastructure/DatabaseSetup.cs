using Microsoft.Data.Sqlite;
using Wreq.Core;

namespace Wreq.Infrastructure;

/// <summary>Makes the tables on the first start, and refuses a database that was made from another data model.</summary>
public sealed class DatabaseSetup(WreqDbContext db, DatabaseFile file)
{
    public async Task<Result> EnsureReadyAsync(CancellationToken ct)
    {
        try
        {
            if (File.Exists(file.Path))
            {
                // Looking must not change anything, so the connection can only read.
                await using var connection = new SqliteConnection(file.ReadOnlyConnectionString);
                await connection.OpenAsync(ct);
                var schema = await DatabaseSchema.ReadAsync(connection, ct);
                if (schema.Count > 0)
                {
                    return schema.SequenceEqual(await DatabaseSchema.ReadExpectedAsync(db, ct))
                        ? Result.Success
                        : OtherModel();
                }
            }

            await CreateAsync(ct);
            return Result.Success;
        }
        catch (SqliteException e)
        {
            return new Error(
                ErrorKind.Conflict, "database.notUsable", $"The database {file.Path} cannot be used: {e.Message}");
        }
    }

    private async Task CreateAsync(CancellationToken ct)
    {
        await using var connection = new SqliteConnection(file.ConnectionString);
        await connection.OpenAsync(ct);
        await using (var command = connection.CreateCommand())
        {
            // With this, reading goes on while something is written. The setting stays in the file.
            command.CommandText = "PRAGMA journal_mode = WAL";
            await command.ExecuteNonQueryAsync(ct);
        }

        // The transaction takes the write lock at once. A second program that starts at the same moment waits here, and then
        // finds the tables.
        await using var transaction = connection.BeginTransaction();
        if ((await DatabaseSchema.ReadAsync(connection, ct)).Count == 0)
        {
            await DatabaseSchema.CreateAsync(connection, db, ct);
        }

        await transaction.CommitAsync(ct);
    }

    private Error OtherModel() => new(
        ErrorKind.Conflict,
        "database.otherModel",
        $"""
        The database {file.Path} was made from another data model. It was not changed.
        To make it again:
          1. Save the projects that are only in it with export-project, in the version of wreq that has made it.
          2. Rename the file.
          3. Start wreq once. It makes a new, empty database.
          4. Take over the users and their tokens with: copy-users <renamed file>
        """);
}
