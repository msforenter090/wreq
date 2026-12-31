using Microsoft.EntityFrameworkCore;
using Wreq.Infrastructure.Items;

namespace Wreq.Infrastructure;

public static class WreqDatabaseOptions
{
    /// <summary>SQLite, with what the queries of wreq need besides.</summary>
    public static DbContextOptionsBuilder UseWreqDatabase(this DbContextOptionsBuilder options, string connectionString) =>
        options.UseSqlite(connectionString).AddInterceptors(TextSearch.OnConnect);
}
