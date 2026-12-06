using Avysen.Data.Backups;
using Avysen.Data.Database;

namespace Avysen.Host.Storage;

/// <summary>
/// Swaps in a restore staged before the last restart, then migrates the database, while the host is
/// starting and before Kestrel or any other service starts. If migrating fails the host does not
/// start, so the UI is never served.
/// </summary>
internal sealed class DatabaseStartup(PendingRestore pendingRestore, DatabaseMigrator migrator) : IHostedLifecycleService
{
    public Task StartingAsync(CancellationToken cancellationToken)
    {
        pendingRestore.Apply();
        return migrator.MigrateAsync(cancellationToken);
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
