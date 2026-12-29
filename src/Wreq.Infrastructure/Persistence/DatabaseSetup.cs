using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Wreq.Infrastructure.Persistence;

/// <summary>
/// Creates the tables from the model. There are no migrations while wreq is in development: a database made from another
/// model is refused, and has to be made again from the seed files (<c>scripts/reseed.sh</c>).
/// </summary>
public static class DatabaseSetup
{
    /// <summary>Creates the tables when the database has none yet.</summary>
    /// <returns>False, with nothing changed, when the database was made from another model than the one of this program.</returns>
    public static bool CreateOrCheck(WreqDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        var model = ModelNumber(db);
        if (!db.Database.EnsureCreated())
        {
            return db.Database.SqlQueryRaw<int>("SELECT user_version AS Value FROM pragma_user_version").Single() == model;
        }

        // user_version is a number in the header of the file that SQLite leaves to the application.
        db.Database.ExecuteSqlRaw(string.Create(CultureInfo.InvariantCulture, $"PRAGMA user_version = {model}"));
        return true;
    }

    // Stands for the model: another table, column, index or constraint gives another number. Never 0, which is what a
    // database has that was not made here.
    private static int ModelNumber(WreqDbContext db)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(db.Database.GenerateCreateScript()));
        return (BinaryPrimitives.ReadInt32LittleEndian(hash) & int.MaxValue) | 1;
    }
}
