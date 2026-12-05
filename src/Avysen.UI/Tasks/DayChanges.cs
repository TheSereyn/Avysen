using Avysen.Core.Time;

namespace Avysen.UI.Tasks;

/// <summary>
/// Tells the views in a circuit when a new day starts in the user's zone, so lists such as Today
/// move on at midnight without a restart.
/// </summary>
public sealed class DayChanges : IDisposable
{
    private readonly UserClock _clock;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock = new();
    private ITimer? _timer;
    private bool _disposed;

    public DayChanges(UserClock clock, TimeProvider timeProvider)
    {
        _clock = clock;
        _timeProvider = timeProvider;
        Arm();
    }

    public event Func<Task>? DayStarted;

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            _timer?.Dispose();
        }
    }

    private void Arm()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _timer?.Dispose();
            var dueIn = _clock.NextMidnight - _clock.UtcNow;
            _timer = _timeProvider.CreateTimer(_ => _ = OnMidnightAsync(), null, dueIn < TimeSpan.Zero ? TimeSpan.Zero : dueIn, Timeout.InfiniteTimeSpan);
        }
    }

    private async Task OnMidnightAsync()
    {
        Arm();
        if (DayStarted is { } dayStarted)
        {
            foreach (var handler in dayStarted.GetInvocationList().Cast<Func<Task>>())
            {
                await handler();
            }
        }
    }
}
