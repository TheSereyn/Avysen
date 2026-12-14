namespace Avysen.Core.Settings;

/// <summary>
/// The saves that a screen has put off for a moment, so that the app can wait for them before it stops. A screen can
/// outlive its window, since the server keeps a disconnected circuit for a while, so without this a save that was
/// pending as the app stopped would be lost, or would run against a database that was already closing.
/// </summary>
public sealed class PendingSaves
{
    private readonly Lock _gate = new();
    private readonly HashSet<Task> _pending = [];

    /// <summary>Remembers a save until it has finished.</summary>
    public Task Track(Task save)
    {
        if (!save.IsCompleted)
        {
            lock (_gate)
            {
                _pending.Add(save);
            }

            _ = save.ContinueWith(
                finished =>
                {
                    lock (_gate)
                    {
                        _pending.Remove(finished);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        return save;
    }

    /// <summary>Waits until every save that is pending, including any started meanwhile, has finished. A save that failed is not rethrown here.</summary>
    public async Task WaitAsync(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            Task[] pending;
            lock (_gate)
            {
                pending = [.. _pending];
            }

            if (pending.Length == 0)
            {
                return;
            }

            await Task.WhenAny(Task.WhenAll(pending), Task.Delay(Timeout.Infinite, cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
            // Give the continuations that remove finished saves a moment, so this doesn't spin.
            await Task.Yield();
        }
    }
}
