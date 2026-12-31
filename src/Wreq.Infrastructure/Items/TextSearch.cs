using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Wreq.Infrastructure.Items;

/// <summary>
/// Finds a text in another one, in upper or lower case. SQLite itself only knows the letters A to Z in both cases, so it would not
/// find <c>Übersicht</c> with <c>übersicht</c>. This function is added to each connection instead.
/// </summary>
public static class TextSearch
{
    private const string FunctionName = "wreq_contains";

    public static IInterceptor OnConnect { get; } = new Connections();

    /// <summary>Only for queries: the database runs it.</summary>
    public static bool Contains(string? text, string word) => throw new NotSupportedException("Only for queries.");

    public static void Declare(ModelBuilder builder) =>
        builder.HasDbFunction(typeof(TextSearch).GetMethod(nameof(Contains))!).HasName(FunctionName);

    private sealed class Connections : DbConnectionInterceptor
    {
        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) => AddTo(connection);

        public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken ct)
        {
            AddTo(connection);
            return Task.CompletedTask;
        }

        private static void AddTo(DbConnection connection) => ((SqliteConnection)connection).CreateFunction(
            FunctionName,
            (string? text, string word) => text?.Contains(word, StringComparison.OrdinalIgnoreCase) == true,
            isDeterministic: true);
    }
}
