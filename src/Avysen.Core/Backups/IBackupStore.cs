namespace Avysen.Core.Backups;

/// <summary>Takes, copies, lists and deletes backup archives (decisions 0014 and 0016).</summary>
public interface IBackupStore
{
    /// <summary>The folder in the data directory that backups are written to.</summary>
    string Folder { get; }

    /// <summary>
    /// Takes a backup of the database, and its attachments unless they are to be left out, into <see cref="Folder"/>,
    /// and checks it against its manifest before returning it.
    /// </summary>
    /// <exception cref="BackupException">The backup could not be taken; nothing was left behind.</exception>
    Task<TakenBackup> CreateAsync(BackupKind kind, bool includeAttachments = true, CancellationToken cancellationToken = default);

    /// <summary>Copies a backup into another folder and checks the copy against its manifest.</summary>
    /// <exception cref="BackupException">The copy could not be made; nothing was left behind.</exception>
    Task<Backup> CopyAsync(Backup backup, string folder, CancellationToken cancellationToken = default);

    /// <summary>The backups in a folder, newest first. A folder that doesn't exist has none.</summary>
    /// <exception cref="BackupException">The folder couldn't be read.</exception>
    IReadOnlyList<Backup> List(string folder);

    /// <exception cref="BackupException">The backup couldn't be deleted, such as when another program has it open.</exception>
    void Delete(Backup backup);
}
