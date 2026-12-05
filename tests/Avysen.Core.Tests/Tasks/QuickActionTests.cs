using Avysen.Core.Tasks;
using Avysen.Core.Tests.Areas;
using Avysen.Core.Time;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.Core.Tests.Tasks;

public class QuickActionTests
{
    private static readonly DateOnly _today = new(2026, 7, 1);
    private readonly MemoryTaskStore _store = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.Zero));
    private readonly TaskService _tasks;

    public QuickActionTests()
    {
        _time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/London"));
        _tasks = new TaskService(_store, new MemoryAreaStore(), new UserClock(_time));
    }

    [Test]
    public async Task Complete_then_undo_puts_the_status_back()
    {
        var task = await CreateAsync("Call", status: WorkTaskStatus.InProgress);

        var undo = await _tasks.CompleteAsync(task);
        await Assert.That((await _tasks.FindAsync(task.Id))!.Status).IsEqualTo(WorkTaskStatus.Done);

        await _tasks.UndoAsync(undo);
        var restored = (await _tasks.FindAsync(task.Id))!;
        await Assert.That(restored.Status).IsEqualTo(WorkTaskStatus.InProgress);
        await Assert.That(restored.CompletedAt).IsNull();
        await Assert.That((await _tasks.GetActivityAsync(task)).Last().NewValue).IsEqualTo("InProgress");
    }

    [Test]
    public async Task Complete_with_open_subtasks_asks_and_undo_reopens_the_subtasks_it_completed()
    {
        var parent = await CreateAsync("Paint the shed");
        var open = await _tasks.CreateSubtaskAsync(parent, "Buy paint");
        var done = await _tasks.CreateSubtaskAsync(parent, "Sand");
        await _tasks.SetStatusAsync(done, WorkTaskStatus.Done);

        await Assert.That(() => _tasks.CompleteAsync(parent)).Throws<OpenSubtasksException>();
        var undo = await _tasks.CompleteAsync(parent, completeOpenSubtasks: true);
        await _tasks.UndoAsync(undo);

        var subtasks = await _tasks.GetSubtasksAsync(parent);
        await Assert.That(subtasks.Single(task => task.Id == open.Id).Status).IsEqualTo(WorkTaskStatus.ToDo);
        await Assert.That(subtasks.Single(task => task.Id == done.Id).Status).IsEqualTo(WorkTaskStatus.Done);
        await Assert.That((await _tasks.FindAsync(parent.Id))!.Status).IsEqualTo(WorkTaskStatus.ToDo);
    }

    [Test]
    public async Task Rescheduling_keeps_the_time_of_day_and_undo_puts_the_old_date_back()
    {
        var task = await CreateAsync("Dentist", due: _today, time: new TimeOnly(15, 30));

        var undo = await _tasks.RescheduleAsync(task, new DateOnly(2026, 7, 3));
        var moved = (await _tasks.FindAsync(task.Id))!;
        await Assert.That(moved.DueDate).IsEqualTo(new DateOnly(2026, 7, 3));
        await Assert.That(_tasks.DetailsOf(moved).DueTime).IsEqualTo(new TimeOnly(15, 30));

        await _tasks.UndoAsync(undo);
        var restored = (await _tasks.FindAsync(task.Id))!;
        await Assert.That(restored.DueDate).IsEqualTo(_today);
        await Assert.That(restored.DueAt).IsEqualTo(new DateTimeOffset(2026, 7, 1, 14, 30, 0, TimeSpan.Zero));
    }

    [Test]
    public async Task Rescheduling_to_no_date_clears_the_time()
    {
        var task = await CreateAsync("Dentist", due: _today, time: new TimeOnly(15, 30));

        await _tasks.RescheduleAsync(task, null);

        var moved = (await _tasks.FindAsync(task.Id))!;
        await Assert.That(moved.DueDate).IsNull();
        await Assert.That(moved.DueAt).IsNull();
    }

    [Test]
    [Arguments("2026-06-25", 1, "2026-07-02")]
    [Arguments("2026-07-01", 1, "2026-07-02")]
    [Arguments("2026-07-04", 1, "2026-07-05")]
    [Arguments(null, 7, "2026-07-08")]
    public async Task Snoozing_counts_from_the_due_date_or_today_whichever_is_later(string? due, int days, string expected)
    {
        var task = await CreateAsync("Call", due: due is null ? null : DateOnly.Parse(due));

        await _tasks.SnoozeAsync(task, days);

        await Assert.That((await _tasks.FindAsync(task.Id))!.DueDate).IsEqualTo(DateOnly.Parse(expected));
    }

    [Test]
    public async Task Undo_leaves_a_task_deleted_since_alone()
    {
        var task = await CreateAsync("Call");
        var undo = await _tasks.CompleteAsync(task);
        await _tasks.DeleteAsync(task);

        await _tasks.UndoAsync(undo);

        await Assert.That(await _tasks.FindAsync(task.Id)).IsNull();
    }

    private Task<WorkTask> CreateAsync(string title, DateOnly? due = null, TimeOnly? time = null, WorkTaskStatus status = WorkTaskStatus.ToDo) =>
        _tasks.CreateAsync(new TaskDetails(title, "", status, Priority.None, due, time, null));
}
