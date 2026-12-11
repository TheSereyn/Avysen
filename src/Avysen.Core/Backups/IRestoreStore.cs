namespace Avysen.Core.Backups;

/// <summary>Checks backup archives and stages one to replace the database at the next start (decision 0016).</summary>
public interface IRestoreStore
{
    /// <summary>Checks an archive's manifest and checksums, and that this version can open it. Changes nothing.</summary>
    /// <exception cref="BackupException">The archive can't be restored; the message says why.</exception>
    Task<BackupDetails> CheckAsync(string archivePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Unpacks the archive into the staging folder, checks the copy again, and marks it ready to be
    /// swapped in when the host next starts.
    /// </summary>
    /// <exception cref="BackupException">The archive can't be restored; nothing is left staged.</exception>
    Task StageAsync(string archivePath, CancellationToken cancellationToken = default);
}

/// <summary>What a checked backup holds, for the user to confirm before restoring it. One taken without attachments leaves those there now as they are.</summary>
public sealed record BackupDetails(DateTimeOffset CreatedAt, BackupKind Kind, string AppVersion, long Records, bool AttachmentsLeftOut = false);
