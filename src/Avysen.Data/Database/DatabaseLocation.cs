using Microsoft.Data.Sqlite;

namespace Avysen.Data.Database;

/// <summary>Where the database file lives, and how to connect to it.</summary>
public sealed record DatabaseLocation(string DatabasePath)
{
    public const string FileName = "avysen.db";

    public static DatabaseLocation InDirectory(string dataDirectory) =>
        new(Path.Combine(dataDirectory, FileName));

    public string ConnectionString { get; } = new SqliteConnectionStringBuilder
    {
        DataSource = DatabasePath,
        Mode = SqliteOpenMode.ReadWriteCreate,
        ForeignKeys = true,
    }.ToString();
}
