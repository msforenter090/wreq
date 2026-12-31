using Microsoft.Data.Sqlite;

namespace Wreq.Infrastructure;

/// <summary>Where the database is.</summary>
public sealed class DatabaseFile
{
    private readonly SqliteConnectionStringBuilder _settings;

    /// <param name="connectionString">For example <c>Data Source=wreq.db</c>.</param>
    /// <param name="folder">Where a relative name starts. Not the folder in which someone happens to start the program: there it
    /// would silently make a new, empty database.</param>
    public DatabaseFile(string connectionString, string folder)
    {
        _settings = new SqliteConnectionStringBuilder(connectionString) { ForeignKeys = true };
        _settings.DataSource = Path = System.IO.Path.GetFullPath(_settings.DataSource, folder);
    }

    /// <summary>A database that someone names on the command line, so relative to where they are.</summary>
    public static DatabaseFile At(string path) => new(
        new SqliteConnectionStringBuilder { DataSource = path }.ConnectionString, Directory.GetCurrentDirectory());

    public string Path { get; }

    public string ConnectionString => _settings.ConnectionString;

    /// <summary>For looking at a database that must not be changed, or created if it is not there.</summary>
    public string ReadOnlyConnectionString =>
        new SqliteConnectionStringBuilder(ConnectionString) { Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ConnectionString;
}
