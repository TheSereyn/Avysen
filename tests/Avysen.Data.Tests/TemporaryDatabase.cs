using Avysen.Data.Backups;
using Avysen.Data.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.Data.Tests;

/// <summary>A real SQLite file in its own temporary data directory, deleted after the test.</summary>
internal sealed class TemporaryDatabase : IDisposable, IDbContextFactory<AvysenDbContext>
{
    public TemporaryDatabase()
    {
        DataDirectory = Path.Combine(Path.GetTempPath(), "avysen-tests", Guid.NewGuid().ToString("N"));
        Location = DatabaseLocation.InDirectory(DataDirectory);
    }

    public string DataDirectory { get; }

    public DatabaseLocation Location { get; }

    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 3, 9, 30, 0, TimeSpan.Zero));

    public string BackupDirectory => Path.Combine(DataDirectory, BackupStore.FolderName);

    public const string AppVersion = "0.0.0-test";

    public BackupStore CreateBackupStore() =>
        new(Location, Time, new BackupStoreOptions(AppVersion), NullLogger<BackupStore>.Instance);

    public DatabaseMigrator CreateMigrator() =>
        new(Location, this, CreateBackupStore(), NullLogger<DatabaseMigrator>.Instance);

    public AvysenDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<AvysenDbContext>().UseSqlite(Location.ConnectionString).Options, Time);

    /// <summary>Runs SQL directly against a database file, outside EF Core.</summary>
    public static void Execute(string databasePath, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    public static List<string> Query(string databasePath, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var values = new List<string>();
        while (reader.Read())
        {
            values.Add(Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture) ?? "");
        }

        return values;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(DataDirectory))
        {
            Directory.Delete(DataDirectory, recursive: true);
        }
    }
}
