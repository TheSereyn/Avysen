namespace Avysen.UI.Captures;

/// <summary>
/// Tells every open Inbox, in any window, that captures were added. One instance serves the whole
/// app, as the quick capture window and the app window each have their own circuit.
/// </summary>
public sealed class InboxChanges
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
