namespace Avysen.UI.Toasts;

/// <summary>A short message with an optional action, such as Undo.</summary>
public sealed record Toast(string Message, string? ActionLabel, Func<Task>? Action);

/// <summary>Shows one toast at a time for a circuit, and dismisses it after a while.</summary>
public sealed class ToastService(TimeProvider timeProvider) : IDisposable
{
    public static readonly TimeSpan ShowFor = TimeSpan.FromSeconds(8);

    private ITimer? _timer;

    public Toast? Current { get; private set; }

    public event Action? Changed;

    public void Show(string message, string? actionLabel = null, Func<Task>? action = null)
    {
        _timer?.Dispose();
        Current = new Toast(message, actionLabel, action);
        _timer = timeProvider.CreateTimer(_ => Dismiss(), null, ShowFor, Timeout.InfiniteTimeSpan);
        Changed?.Invoke();
    }

    public void Dismiss()
    {
        _timer?.Dispose();
        _timer = null;
        if (Current is not null)
        {
            Current = null;
            Changed?.Invoke();
        }
    }

    /// <summary>Runs the toast's action once and dismisses it.</summary>
    public async Task RunActionAsync()
    {
        var action = Current?.Action;
        Dismiss();
        if (action is not null)
        {
            await action();
        }
    }

    public void Dispose() => _timer?.Dispose();
}
