namespace Avysen.Host.Backups;

/// <summary>
/// Desktop notifications through the shell. The control channel connects a sender when it runs;
/// without the shell, as under <c>dotnet watch</c>, notifications go nowhere.
/// </summary>
public sealed class ShellNotifications
{
    private Func<string, string, Task>? _send;

    /// <summary>Connects the shell. Returns a handle that disconnects it.</summary>
    public IDisposable Connect(Func<string, string, Task> send)
    {
        _send = send;
        return new Disconnect(this, send);
    }

    /// <summary>Shows a notification if the shell is there. The text must not hold record content or file paths.</summary>
    public Task NotifyAsync(string title, string body) => _send?.Invoke(title, body) ?? Task.CompletedTask;

    private sealed class Disconnect(ShellNotifications owner, Func<string, string, Task> send) : IDisposable
    {
        public void Dispose() => Interlocked.CompareExchange(ref owner._send, null, send);
    }
}
