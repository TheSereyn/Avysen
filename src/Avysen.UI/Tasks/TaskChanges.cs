namespace Avysen.UI.Tasks;

/// <summary>Tells the task lists showing in a circuit that tasks changed, so they read them again.</summary>
public sealed class TaskChanges
{
    public event Func<Task>? Changed;

    public async Task NotifyAsync()
    {
        if (Changed is { } changed)
        {
            foreach (var handler in changed.GetInvocationList().Cast<Func<Task>>())
            {
                await handler();
            }
        }
    }
}
