using Avysen.Core.Settings;

namespace Avysen.Core.Tests.Settings;

public class PendingSavesTests
{
    [Test]
    public async Task Waiting_with_nothing_pending_returns_at_once()
    {
        await new PendingSaves().WaitAsync();
    }

    [Test]
    public async Task Waiting_returns_only_when_the_tracked_save_has_finished()
    {
        var saves = new PendingSaves();
        var gate = new TaskCompletionSource();
        var saved = false;
        _ = saves.Track(Task.Run(async () =>
        {
            await gate.Task;
            saved = true;
        }));

        var waiting = saves.WaitAsync();
        await Assert.That(waiting.IsCompleted).IsFalse();
        gate.SetResult();
        await waiting;

        await Assert.That(saved).IsTrue();
    }

    [Test]
    public async Task A_save_that_fails_does_not_fail_the_wait()
    {
        var saves = new PendingSaves();
        var failed = saves.Track(Task.Run(async () =>
        {
            await Task.Yield();
            throw new InvalidOperationException("Synthetic failure.");
        }));

        await saves.WaitAsync();

        await Assert.That(failed.IsFaulted).IsTrue();
    }
}
