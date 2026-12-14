using Avysen.Core.Settings;

namespace Avysen.Host.Storage;

/// <summary>
/// Holds the host's stop until the saves that screens have put off for a moment are done, so the last change a person
/// made is kept, and nothing writes to the database once the host has stopped.
/// </summary>
public sealed class PendingSavesService(PendingSaves saves) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => saves.WaitAsync(cancellationToken);
}
