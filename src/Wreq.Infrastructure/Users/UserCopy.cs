using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Wreq.Core;
using Wreq.Core.Seeding;
using Wreq.Core.Users;

namespace Wreq.Infrastructure.Users;

/// <summary>
/// Takes over the users and their tokens from an older database, for one that was made again. The other tables of the older
/// database can be of any data model, but those of the users have to be the same.
/// </summary>
public sealed class UserCopy(WreqDbContext db)
{
    private static readonly string[] _tables = [nameof(WreqDbContext.Users), nameof(WreqDbContext.AccessTokens)];

    /// <returns>How many people were copied. The user of the seed files is copied too, but is nobody.</returns>
    public async Task<Result<int>> CopyFromAsync(DatabaseFile older, CancellationToken ct)
    {
        if (!File.Exists(older.Path))
        {
            return new Error(ErrorKind.NotFound, "database.notFound", $"There is no file {older.Path}.");
        }

        List<User> users;
        List<AccessToken> tokens;
        try
        {
            await using var connection = new SqliteConnection(older.ReadOnlyConnectionString);
            await connection.OpenAsync(ct);

            // Everything is read in one transaction, because a program that still uses the older database can change it meanwhile.
            await using var reading = connection.BeginTransaction(deferred: true);
            var schema = await DatabaseSchema.ReadAsync(connection, ct);
            var expected = await DatabaseSchema.ReadExpectedAsync(db, ct);
            if (!OfUsers(schema).SequenceEqual(OfUsers(expected)))
            {
                return new Error(
                    ErrorKind.Conflict,
                    "database.otherUsers",
                    $"The tables of the users in {older.Path} are different, so they cannot be copied. "
                    + "Nothing was changed. Add the users again with: add-user <email> <name>");
            }

            await using var source = new WreqDbContext(
                new DbContextOptionsBuilder<WreqDbContext>().UseSqlite(connection).Options);
            await source.Database.UseTransactionAsync(reading, ct);
            users = await source.Users.AsNoTracking().ToListAsync(ct);
            tokens = await source.AccessTokens.AsNoTracking().ToListAsync(ct);
        }
        catch (SqliteException e)
        {
            return new Error(ErrorKind.Conflict, "database.notUsable", $"The database {older.Path} cannot be read: {e.Message}");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.Users.AnyAsync(ct))
        {
            return new Error(
                ErrorKind.Conflict,
                "database.hasUsers",
                "This database already has users. Nothing was copied. Copy the users into a new database, before anything is seeded.");
        }

        db.Users.AddRange(users);
        await db.SaveChangesAsync(ct);
        db.AccessTokens.AddRange(tokens);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        await transaction.CommitAsync(ct);
        return users.Count(user => user.EmailKey != SeedAuthor.Key);
    }

    private static IEnumerable<string> OfUsers(IEnumerable<(string Table, string Sql)> schema) =>
        schema.Where(entry => _tables.Contains(entry.Table)).Select(entry => entry.Sql);
}
