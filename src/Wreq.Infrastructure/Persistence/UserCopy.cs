using Microsoft.EntityFrameworkCore;

namespace Wreq.Infrastructure.Persistence;

/// <summary>
/// Takes the users and their tokens over from an older database file, when the database is made again. Unlike everything
/// else they cannot be in the seed files, because those are public.
/// </summary>
public static class UserCopy
{
    private const string Tables = "'Users', 'AccessTokens'";

    /// <summary>Copies the users this database does not have yet, with their tokens. The older file is not changed.</summary>
    /// <returns>How many users were copied, or null when the older file has no such tables or they look different.</returns>
    public static async Task<int?> CopyAsync(WreqDbContext db, string olderFile, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        if (!File.Exists(olderFile))
        {
            throw new FileNotFoundException("There is no such database.", olderFile); // ATTACH would make an empty one
        }

        await db.Database.OpenConnectionAsync(ct); // ATTACH only counts for one connection
        try
        {
            await db.Database.ExecuteSqlAsync($"ATTACH DATABASE {olderFile} AS older", ct);
            var different = await db.Database.SqlQueryRaw<int>(
                $"""
                SELECT COUNT(*) AS Value FROM main.sqlite_master AS now
                WHERE now.type = 'table' AND now.name IN ({Tables})
                  AND NOT EXISTS (SELECT 1 FROM older.sqlite_master AS old WHERE old.name = now.name AND old.sql = now.sql)
                """).SingleAsync(ct);
            if (different > 0)
            {
                return null;
            }

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var users = await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO main.Users SELECT * FROM older.Users WHERE PublicId NOT IN (SELECT PublicId FROM main.Users)", ct);
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO main.AccessTokens SELECT * FROM older.AccessTokens WHERE PublicId NOT IN (SELECT PublicId FROM main.AccessTokens)", ct);
            await transaction.CommitAsync(ct);
            return users;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
