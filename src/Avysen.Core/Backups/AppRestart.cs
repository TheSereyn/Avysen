namespace Avysen.Core.Backups;

/// <summary>
/// Restarting the host, which only the shell can do. The control channel connects it when it runs;
/// without the shell, as under <c>dotnet watch</c>, it isn't available and the user restarts by hand.
/// </summary>
public sealed class AppRestart
{
    private Func<Task>? _restart;

    public bool IsAvailable => _restart is not null;

    /// <summary>Connects the shell's restart. Returns a handle that disconnects it.</summary>
    public IDisposable Connect(Func<Task> restart)
    {
        _restart = restart;
        return new Disconnect(this, restart);
    }

    /// <summary>Asks the shell to restart the host. Returns false if there is no shell to ask.</summary>
    public async Task<bool> RequestAsync()
    {
        if (_restart is not { } restart)
        {
            return false;
        }

        await restart();
        return true;
    }

    private sealed class Disconnect(AppRestart owner, Func<Task> restart) : IDisposable
    {
        public void Dispose() => Interlocked.CompareExchange(ref owner._restart, null, restart);
    }
}
