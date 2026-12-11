using Avysen.Core.Backups;
using Avysen.Data.Attachments;
using Avysen.Data.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Avysen.Data.Backups;

/// <summary>
/// Checks backup archives and stages one in <c>restore/</c> in the data directory, to be swapped in
/// by <see cref="PendingRestore"/> when the host next starts (decision 0016).
/// </summary>
public sealed partial class RestoreStore(
    DatabaseLocation location,
    IDbContextFactory<AvysenDbContext> contextFactory,
    ExpectedSchema expectedSchema,
    ILogger<RestoreStore> logger) : IRestoreStore
{
    public async Task<BackupDetails> CheckAsync(string archivePath, CancellationToken cancellationToken = default)
    {
        var manifest = await ReadAsync(archivePath, extractTo: null, cancellationToken);
        CheckFiles(manifest);
        await CheckSchemaAsync(manifest, cancellationToken);
        return new BackupDetails(manifest.CreatedAt, manifest.ParsedKind!.Value, manifest.AppVersion, manifest.Records.Values.Sum(), manifest.AttachmentsLeftOut);
    }

    public async Task StageAsync(string archivePath, CancellationToken cancellationToken = default)
    {
        var staging = PendingRestore.StagingFolder(location);
        PendingRestore.Discard(location);
        try
        {
            var manifest = await ReadAsync(archivePath, staging, cancellationToken);
            CheckFiles(manifest);
            await CheckSchemaAsync(manifest, cancellationToken);

            // The attachments come in together with the database, replacing those there now; a backup from before
            // attachments has none, so it replaces them with none. One taken without them stages no folder, and
            // those there now stay.
            if (!manifest.AttachmentsLeftOut)
            {
                Directory.CreateDirectory(Path.Combine(staging, BackupArchive.AttachmentsFolder));
            }

            var database = Path.Combine(staging, BackupArchive.DatabaseEntry);
            await CheckStagedAsync(database, manifest, cancellationToken);
            await File.WriteAllTextAsync(Path.Combine(staging, PendingRestore.ReadyMarker), manifest.CreatedAt.ToString("O"), cancellationToken);
            LogStaged();
        }
        catch
        {
            PendingRestore.Discard(location);
            throw;
        }
    }

    private async Task<BackupManifest> ReadAsync(string archivePath, string? extractTo, CancellationToken cancellationToken)
    {
        try
        {
            return extractTo is null
                ? await BackupArchive.VerifyAsync(archivePath, cancellationToken)
                : await BackupArchive.ExtractAsync(archivePath, extractTo, cancellationToken);
        }
        catch (InvalidDataException exception)
        {
            LogRefused(exception.Message);
            throw new BackupException($"This backup can't be restored. {exception.Message}", exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogUnreadable(exception);
            throw new BackupException("The backup file couldn't be read.", exception);
        }
    }

    /// <summary>
    /// A backup holds the database and attachments, each named by its SHA-256, which the archive has checked its
    /// bytes against. Anything else is refused.
    /// </summary>
    private void CheckFiles(BackupManifest manifest)
    {
        if (manifest.AttachmentsLeftOut && manifest.Files.Count > 1)
        {
            throw Refused("This backup can't be restored. It holds files its manifest says were left out.");
        }

        var prefix = BackupArchive.AttachmentsFolder + "/";
        foreach (var file in manifest.Files)
        {
            if (file.Path != BackupArchive.DatabaseEntry
                && !(file.Path.StartsWith(prefix, StringComparison.Ordinal) && AttachmentFolder.IsHash(file.Path[prefix.Length..]) && file.Path[prefix.Length..] == file.Sha256))
            {
                throw Refused("This backup can't be restored. It holds files Avysen doesn't make.");
            }
        }
    }

    /// <summary>Refuses a database from a newer version, or one that isn't Avysen's.</summary>
    private async Task CheckSchemaAsync(BackupManifest manifest, CancellationToken cancellationToken)
    {
        if (manifest.SchemaVersion is not { } schema)
        {
            throw Refused("This backup can't be restored. It doesn't hold an Avysen database.");
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (!context.Database.GetMigrations().Contains(schema, StringComparer.Ordinal))
        {
            throw Refused("This backup can't be restored. It was made by a newer version of Avysen.");
        }
    }

    /// <summary>
    /// Checks the unpacked database as SQLite sees it: sound, with the tables its migration
    /// makes, no broken references, and holding what the manifest says.
    /// </summary>
    private async Task CheckStagedAsync(string database, BackupManifest manifest, CancellationToken cancellationToken)
    {
        try
        {
            await DatabaseSnapshot.CheckIntegrityAsync(database, cancellationToken);
            if (await DatabaseSnapshot.SchemaVersionAsync(database, cancellationToken) != manifest.SchemaVersion)
            {
                throw new InvalidDataException("The database's schema isn't the one its manifest says.");
            }

            await CheckStructureAsync(database, manifest.SchemaVersion!, cancellationToken);
            await DatabaseSnapshot.CheckReferencesAsync(database, cancellationToken);

            var counts = await DatabaseSnapshot.CountRecordsAsync(database, cancellationToken);
            if (counts.Count != manifest.Records.Count || counts.Any(count => !manifest.Records.TryGetValue(count.Key, out var expected) || expected != count.Value))
            {
                throw new InvalidDataException("The database doesn't hold the records its manifest lists.");
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or Microsoft.Data.Sqlite.SqliteException)
        {
            LogRefused(exception.Message);
            throw new BackupException("This backup can't be restored. The database in it failed its checks.", exception);
        }
    }

    /// <summary>Refuses a database with a trigger or a view, or whose tables or columns aren't those its migration makes.</summary>
    private async Task CheckStructureAsync(string database, string migrationId, CancellationToken cancellationToken)
    {
        var expected = await expectedSchema.ForMigrationAsync(migrationId, cancellationToken);
        if (await DatabaseSnapshot.HasTriggersOrViewsAsync(database, cancellationToken)
            || !expected.SetEquals(await DatabaseSnapshot.ReadColumnsAsync(database, cancellationToken)))
        {
            // Names come from the file, so none is logged.
            throw Refused("This backup can't be restored. Its database isn't laid out the way Avysen makes one, so it may have been changed outside Avysen.");
        }
    }

    private BackupException Refused(string message)
    {
        LogRefused(message);
        return new BackupException(message);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Staged a backup to restore at the next start.")]
    private partial void LogStaged();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refused to restore a backup: {Reason}")]
    private partial void LogRefused(string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not read a backup to restore.")]
    private partial void LogUnreadable(Exception exception);
}
