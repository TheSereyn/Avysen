using Avysen.Core.Backups;
using Avysen.Core.Settings;
using Avysen.Data.Backups;
using Avysen.Data.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Avysen.Data.Database;

/// <summary>
/// Brings the database up to date at start-up. Before applying pending migrations to an existing
/// database it takes a backup, and if migrating fails it puts the database back from that backup.
/// </summary>
public sealed partial class DatabaseMigrator(
    DatabaseLocation location,
    IDbContextFactory<AvysenDbContext> contextFactory,
    BackupStore backups,
    ILogger<DatabaseMigrator> logger)
{
    /// <summary>Applies any pending migrations. Returns the path of the backup taken first, if one was needed.</summary>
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

        string? copy = null;
        if (existed)
        {
            try
            {
                copy = (await backups.CreateAsync(BackupKind.BeforeMigration, await IncludesAttachmentsAsync(cancellationToken), cancellationToken)).Backup.Path;
            }
            catch (BackupException exception)
            {
                // Without a backup there is nothing to fall back on, so the database is left as it is.
                throw new DatabaseMigrationException("The database was not migrated, because the backup taken first failed.", exception);
            }

            LogCopied();
        }

        try
        {
            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
            await context.Database.MigrateAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogMigrationFailed(exception, pending.Length);
            await RestoreAsync(copy, cancellationToken);
            throw new DatabaseMigrationException(
                copy is null
                    ? "Creating the database failed. The incomplete database file was removed."
                    : "Migrating the database failed. The database was restored from the backup taken before migrating.",
                exception);
        }

        await UseWriteAheadLogAsync(cancellationToken);
        LogMigrated(pending.Length);
        return copy;
    }

    /// <summary>Whether the user wants attachments in backups, read from the database before it is migrated.</summary>
    private async Task<bool> IncludesAttachmentsAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await new SettingsService(new SettingsStore(contextFactory)).GetAsync(BackupService.IncludeAttachmentsSetting, cancellationToken);
        }
        catch (SqliteException)
        {
            // Its settings aren't in a form this version reads before migrating, so the backup holds everything.
            return true;
        }
    }

    private async Task RestoreAsync(string? copy, CancellationToken cancellationToken)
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

        var staging = Path.Combine(Path.GetDirectoryName(copy)!, $".restore-{Guid.NewGuid():N}");
        try
        {
            await BackupArchive.ExtractAsync(copy, staging, cancellationToken);
            File.Copy(Path.Combine(staging, BackupArchive.DatabaseEntry), location.DatabasePath, overwrite: true);
        }
        finally
        {
            Directory.Delete(staging, recursive: true);
        }

        LogRestored();
    }

    private async Task UseWriteAheadLogAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The database is up to date.")]
    private partial void LogUpToDate();

    [LoggerMessage(Level = LogLevel.Information, Message = "Took a backup of the database before migrating.")]
    private partial void LogCopied();

    [LoggerMessage(Level = LogLevel.Information, Message = "Applied {Count} database migration(s).")]
    private partial void LogMigrated(int count);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Applying {Count} database migration(s) failed.")]
    private partial void LogMigrationFailed(Exception exception, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Restored the database from the backup taken before migrating.")]
    private partial void LogRestored();
}
