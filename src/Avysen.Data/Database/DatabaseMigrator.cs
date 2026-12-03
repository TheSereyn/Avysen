using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Avysen.Data.Database;

/// <summary>
/// Brings the database up to date at start-up. Before applying pending migrations to an existing
/// database it takes a consistent copy, and if migrating fails it puts that copy back.
/// </summary>
public sealed partial class DatabaseMigrator(
    DatabaseLocation location,
    IDbContextFactory<AvysenDbContext> contextFactory,
    TimeProvider time,
    ILogger<DatabaseMigrator> logger)
{
    public const string BackupFolderName = "backups";

    /// <summary>Applies any pending migrations. Returns the copy taken first, if one was needed.</summary>
    /// <exception cref="DatabaseMigrationException">Migrating failed; the database was restored.</exception>
    public async Task<string?> MigrateAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(location.DatabasePath)!);
        var existed = File.Exists(location.DatabasePath);

        string[] pending;
        await using (var context = await contextFactory.CreateDbContextAsync(cancellationToken))
        {
            pending = [.. await context.Database.GetPendingMigrationsAsync(cancellationToken)];
        }

        if (pending.Length == 0)
        {
            await UseWriteAheadLogAsync(cancellationToken);
            LogUpToDate();
            return null;
        }

        var copy = existed ? await CopyDatabaseAsync(cancellationToken) : null;

        try
        {
            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
            await context.Database.MigrateAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogMigrationFailed(exception, pending.Length);
            Restore(copy);
            throw new DatabaseMigrationException(
                copy is null
                    ? "Creating the database failed. The incomplete database file was removed."
                    : "Migrating the database failed. The database was restored from the copy taken before migrating.",
                exception);
        }

        await UseWriteAheadLogAsync(cancellationToken);
        LogMigrated(pending.Length);
        return copy;
    }

    private async Task<string> CopyDatabaseAsync(CancellationToken cancellationToken)
    {
        var folder = Path.Combine(Path.GetDirectoryName(location.DatabasePath)!, BackupFolderName);
        Directory.CreateDirectory(folder);
        var stamp = time.GetUtcNow().ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        var copyPath = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(location.DatabasePath)}-before-migration-{stamp}.db");

        // The online backup API gives a consistent copy, including anything still in the write-ahead log.
        await using var source = new SqliteConnection(location.ConnectionString);
        await using var destination = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = copyPath, Pooling = false }.ToString());
        await source.OpenAsync(cancellationToken);
        await destination.OpenAsync(cancellationToken);
        source.BackupDatabase(destination);
        await destination.CloseAsync();
        await source.CloseAsync();
        SqliteConnection.ClearPool(source);

        LogCopied();
        return copyPath;
    }

    private void Restore(string? copy)
    {
        using (var connection = new SqliteConnection(location.ConnectionString))
        {
            SqliteConnection.ClearPool(connection);
        }

        foreach (var suffix in new[] { "-wal", "-shm" })
        {
            File.Delete(location.DatabasePath + suffix);
        }

        if (copy is null)
        {
            File.Delete(location.DatabasePath);
            return;
        }

        File.Copy(copy, location.DatabasePath, overwrite: true);
        LogRestored();
    }

    private async Task UseWriteAheadLogAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The database is up to date.")]
    private partial void LogUpToDate();

    [LoggerMessage(Level = LogLevel.Information, Message = "Took a copy of the database before migrating.")]
    private partial void LogCopied();

    [LoggerMessage(Level = LogLevel.Information, Message = "Applied {Count} database migration(s).")]
    private partial void LogMigrated(int count);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Applying {Count} database migration(s) failed.")]
    private partial void LogMigrationFailed(Exception exception, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Restored the database from the copy taken before migrating.")]
    private partial void LogRestored();
}
