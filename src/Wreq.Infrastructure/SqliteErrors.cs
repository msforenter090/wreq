using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Wreq.Infrastructure;

internal static class SqliteErrors
{
    private const int UniqueConstraint = 2067; // SQLITE_CONSTRAINT_UNIQUE

    /// <summary>Whether a row was refused because another one has the same value in a column that is unique.</summary>
    public static bool IsTaken(this DbUpdateException e, string table, string column) =>
        e.InnerException is SqliteException { SqliteExtendedErrorCode: UniqueConstraint } inner
        && inner.Message.Contains($"{table}.{column}", StringComparison.Ordinal);
}
