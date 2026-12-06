namespace Avysen.Core.Backups;

/// <summary>
/// Restores a backup (decision 0016): the archive is checked before anything changes, the current
/// data is backed up, the archive is unpacked into a staging folder and checked again, and the host
/// restarts to swap it in.
/// </summary>
public sealed class RestoreService(IRestoreStore store, BackupService backups, AppRestart restart)
{
    /// <summary>Whether the host can restart by itself to finish a restore.</summary>
    public bool CanRestart => restart.IsAvailable;

    /// <inheritdoc cref="IRestoreStore.CheckAsync"/>
    public Task<BackupDetails> CheckAsync(string archivePath, CancellationToken cancellationToken = default) =>
        store.CheckAsync(archivePath, cancellationToken);

    /// <summary>
    /// Restores the backup at <paramref name="archivePath"/>. Returns true if the host is restarting
    /// to finish, and false if the user must restart Avysen.
    /// </summary>
    /// <exception cref="BackupException">The archive can't be restored, or the current data couldn't be backed up first. Nothing changed.</exception>
    public async Task<bool> RestoreAsync(string archivePath, CancellationToken cancellationToken = default)
    {
        await store.CheckAsync(archivePath, cancellationToken);
        await backups.BackUpAsync(BackupKind.BeforeRestore, cancellationToken);
        await store.StageAsync(archivePath, cancellationToken);
        return await restart.RequestAsync();
    }
}
