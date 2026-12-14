using Avysen.Core.Backups;
using Avysen.Data.Attachments;
using Avysen.Data.Database;
using Microsoft.Extensions.Logging;

namespace Avysen.Data.Backups;

/// <summary>
/// Backup archives in the <c>backups</c> folder of the data directory (decision 0016). Each is
/// written under a <c>.partial</c> name, checked against its manifest and only then renamed into
/// place, so a backup that exists under its own name has been checked.
/// </summary>
public sealed partial class BackupStore(DatabaseLocation location, TimeProvider time, BackupStoreOptions options, ILogger<BackupStore> logger) : IBackupStore
{
    public const string FolderName = "backups";

    private const string Partial = ".partial";

    public string Folder { get; } = Path.Combine(Path.GetDirectoryName(location.DatabasePath)!, FolderName);

    public async Task<TakenBackup> CreateAsync(BackupKind kind, bool includeAttachments = true, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var createdAt = new DateTimeOffset(now.Ticks - (now.Ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
        string? archive = null;
        string? database = null;

        try
        {
            Directory.CreateDirectory(Folder);
            var path = AvailablePath(Folder, createdAt, kind, !includeAttachments);
            archive = path + Partial;
            database = Path.ChangeExtension(path, ".db") + Partial;
            await DatabaseSnapshot.TakeAsync(location.ConnectionString, database, cancellationToken);
            var sources = new Dictionary<string, string> { [BackupArchive.DatabaseEntry] = database };
            var files = new List<BackupFile> { await BackupArchive.DescribeAsync(BackupArchive.DatabaseEntry, database, cancellationToken) };
            var missing = includeAttachments ? await AddAttachmentsAsync(database, files, sources, cancellationToken) : 0;
            var manifest = new BackupManifest(
                BackupManifest.CurrentFormat,
                BackupNames.KindName(kind),
                createdAt,
                options.AppVersion,
                await DatabaseSnapshot.SchemaVersionAsync(database, cancellationToken),
                await DatabaseSnapshot.CountRecordsAsync(database, cancellationToken),
                files,
                AttachmentsLeftOut: !includeAttachments);

            await BackupArchive.WriteAsync(archive, manifest, sources, cancellationToken);
            await BackupArchive.VerifyAsync(archive, cancellationToken);
            File.Move(archive, path);
            LogCreated(BackupNames.KindName(kind));
            return new TakenBackup(new Backup(path, createdAt, kind, new FileInfo(path).Length, !includeAttachments), missing);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogCreateFailed(exception, BackupNames.KindName(kind));
            throw new BackupException("The backup couldn't be taken. The logs have the details.", exception);
        }
        finally
        {
            DeleteQuietly(database);
            if (database is not null)
            {
                DeleteQuietly(database + "-wal");
                DeleteQuietly(database + "-shm");
                DeleteQuietly(database + "-journal");
            }

            DeleteQuietly(archive);
        }
    }

    public async Task<Backup> CopyAsync(Backup backup, string folder, CancellationToken cancellationToken = default)
    {
        string? partial = null;
        try
        {
            var path = AvailablePath(folder, backup.CreatedAt, backup.Kind, backup.AttachmentsLeftOut);
            partial = path + Partial;
            await using (var source = new FileStream(backup.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
            await using (var destination = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await source.CopyToAsync(destination, cancellationToken);
                await destination.FlushAsync(cancellationToken);
                destination.Flush(flushToDisk: true);
            }

            await BackupArchive.VerifyAsync(partial, cancellationToken);
            File.Move(partial, path);
            return backup with { Path = path };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogCopyFailed(exception);
            throw new BackupException("The backup couldn't be copied to the second folder. The logs have the details.", exception);
        }
        finally
        {
            DeleteQuietly(partial);
        }
    }

    public IReadOnlyList<Backup> List(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        try
        {
            return [.. new DirectoryInfo(folder).EnumerateFiles("avysen-backup-*" + BackupNames.Extension)
                .Select(file => BackupNames.TryParse(file.Name, out var createdAt, out var kind, out var attachmentsLeftOut)
                    ? new Backup(file.FullName, createdAt, kind, file.Length, attachmentsLeftOut)
                    : null)
                .OfType<Backup>()
                .OrderByDescending(backup => backup.CreatedAt)
                .ThenByDescending(backup => backup.Path, StringComparer.Ordinal)];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            LogListFailed(exception);
            throw new BackupException("The folder of backups couldn't be read. The logs have the details.", exception);
        }
    }

    public void Delete(Backup backup)
    {
        try
        {
            File.Delete(backup.Path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogDeleteFailed(exception, BackupNames.KindName(backup.Kind));
            throw new BackupException("An old backup couldn't be deleted. The logs have the details.", exception);
        }

        LogDeleted(BackupNames.KindName(backup.Kind));
    }

    /// <summary>
    /// Adds the attachments the snapshot records to the files to back up, each file once, as they are in the attachments folder. Files are named by
    /// their bytes and never change, so they can be read while the app runs. One that is missing, or whose bytes no
    /// longer match its name, is left out rather than stopping the backup. Gives how many were.
    /// </summary>
    private async Task<int> AddAttachmentsAsync(string database, List<BackupFile> files, Dictionary<string, string> sources, CancellationToken cancellationToken)
    {
        var folder = AttachmentFolder.InDirectory(Path.GetDirectoryName(location.DatabasePath)!);
        var left = 0;
        foreach (var hash in await DatabaseSnapshot.AttachmentHashesAsync(database, cancellationToken))
        {
            var path = AttachmentFolder.IsHash(hash) ? folder.PathOf(hash) : null;
            if (path is null || !File.Exists(path))
            {
                left++;
                continue;
            }

            var entry = $"{BackupArchive.AttachmentsFolder}/{hash}";
            var described = await BackupArchive.DescribeAsync(entry, path, cancellationToken);
            if (described.Sha256 != hash)
            {
                left++;
                continue;
            }

            sources[entry] = path;
            files.Add(described);
        }

        if (left > 0)
        {
            LogAttachmentsLeftOut(left);
        }

        return left;
    }

    private static string AvailablePath(string folder, DateTimeOffset createdAt, BackupKind kind, bool attachmentsLeftOut)
    {
        for (var number = 1; ; number++)
        {
            var path = Path.Combine(folder, BackupNames.FileName(createdAt, kind, number, attachmentsLeftOut));
            if (!File.Exists(path) && !File.Exists(path + Partial))
            {
                return path;
            }
        }
    }

    private void DeleteQuietly(string? path)
    {
        if (path is null)
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogCleanUpFailed(exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Left {Count} attachment(s) out of a backup: missing, or not matching their names.")]
    private partial void LogAttachmentsLeftOut(int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Took a {Kind} backup.")]
    private partial void LogCreated(string kind);

    [LoggerMessage(Level = LogLevel.Error, Message = "Taking a {Kind} backup failed.")]
    private partial void LogCreateFailed(Exception exception, string kind);

    [LoggerMessage(Level = LogLevel.Error, Message = "Copying a backup to the second folder failed.")]
    private partial void LogCopyFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted an old {Kind} backup.")]
    private partial void LogDeleted(string kind);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete an old {Kind} backup.")]
    private partial void LogDeleteFailed(Exception exception, string kind);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not list a folder of backups.")]
    private partial void LogListFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove a partly written backup file.")]
    private partial void LogCleanUpFailed(Exception exception);
}

/// <summary>What the store writes into each manifest about the app taking the backup.</summary>
public sealed record BackupStoreOptions(string AppVersion);
