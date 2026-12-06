using Avysen.Core.Backups;

namespace Avysen.Host.Backups;

/// <summary>
/// Takes the daily backup at the chosen time, or as soon as the host starts if one was missed
/// (decision 0016). It looks again at least every 15 minutes, so a computer that slept through the
/// time, or a clock that changed, doesn't hold the backup up for long, and at once when the
/// settings change.
/// </summary>
public sealed partial class BackupScheduler(
    BackupService backups,
    ShellNotifications notifications,
    TimeProvider time,
    ILogger<BackupScheduler> logger) : BackgroundService
{
    public static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(15);

    /// <summary>After a failure, how long to wait before trying again.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromHours(1);

    private CancellationTokenSource? _waiting;
    private int _changes;
    private DateTimeOffset _retryAt = DateTimeOffset.MinValue;
    private bool _failing;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        backups.Changed += WakeAsync;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var changes = Volatile.Read(ref _changes);
                try
                {
                    await RunOnceAsync(changes, stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    // Any failure, such as a backups folder that can't be read, is retried later
                    // rather than stopping the host.
                    await FailedAsync(exception);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            backups.Changed -= WakeAsync;
        }
    }

    /// <summary>Waits for the next backup, up to the longest wait, or takes it if it's due.</summary>
    private async Task RunOnceAsync(int changes, CancellationToken stoppingToken)
    {
        var now = time.GetUtcNow();
        var due = now < _retryAt ? _retryAt : await backups.NextDailyAsync(stoppingToken);
        if (due < _retryAt)
        {
            due = _retryAt;
        }

        var wait = due - now;
        if (wait > TimeSpan.Zero)
        {
            await WaitAsync(wait < LongestWait ? wait : LongestWait, changes, stoppingToken);
            return;
        }

        var result = await backups.BackUpAsync(BackupKind.Daily, stoppingToken);
        _failing = false;
        _retryAt = DateTimeOffset.MinValue;
        if (result.Problem is { } problem)
        {
            await NotifyAsync("Backup needs attention", $"Today's backup was taken. {problem}");
        }
    }

    private async Task FailedAsync(Exception exception)
    {
        LogFailed(exception);
        _retryAt = time.GetUtcNow() + RetryAfter;
        if (!_failing)
        {
            // Once per run of failures, not on every retry.
            _failing = true;
            var reason = exception is BackupException ? $" {exception.Message}" : " The logs have the details.";
            await NotifyAsync("Backup failed", $"Today's backup couldn't be taken. Avysen will try again in an hour.{reason}");
        }
    }

    /// <summary>A notification that can't be shown, such as when the shell has gone, is logged and doesn't count as a failed backup.</summary>
    private async Task NotifyAsync(string title, string body)
    {
        try
        {
            await notifications.NotifyAsync(title, body);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogNotifyFailed(exception);
        }
    }

    /// <summary>Waits, unless the settings changed since <paramref name="changes"/> was read, in which case it returns at once.</summary>
    private async Task WaitAsync(TimeSpan wait, int changes, CancellationToken stoppingToken)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        _waiting = waiting;
        try
        {
            if (Volatile.Read(ref _changes) != changes)
            {
                return;
            }

            await Task.Delay(wait, time, waiting.Token);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            // The settings changed: work out the next backup again.
        }
        finally
        {
            _waiting = null;
        }
    }

    private Task WakeAsync()
    {
        Interlocked.Increment(ref _changes);
        try
        {
            _waiting?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The daily backup failed.")]
    private partial void LogFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not show a backup notification.")]
    private partial void LogNotifyFailed(Exception exception);
}
