using Avysen.Core.Areas;
using Avysen.Core.Records;
using Avysen.Core.Tasks;
using Avysen.Core.Tests.Areas;
using Avysen.Core.Time;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.Core.Tests.Tasks;

public class TaskServiceTests
{
    private readonly MemoryTaskStore _store = new();
    private readonly MemoryAreaStore _areaStore = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.Zero));
    private readonly TaskService _tasks;
    private readonly AreaService _areas;

    public TaskServiceTests()
    {
        _time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/London"));
        _tasks = new TaskService(_store, _areaStore, new UserClock(_time));
        _areas = new AreaService(_areaStore, _time);
    }

    [Test]
    public async Task Creating_a_task_trims_the_title_and_logs_its_creation()
    {
        var task = await _tasks.CreateAsync("  Buy milk ");

        await Assert.That(task.Title).IsEqualTo("Buy milk");
        await Assert.That(task.Status).IsEqualTo(WorkTaskStatus.ToDo);
        await Assert.That(task.Priority).IsEqualTo(Priority.None);
        var activity = await _tasks.GetActivityAsync(task);
        await Assert.That(activity.Single().Kind).IsEqualTo(TaskActivityKind.Created);
        await Assert.That(activity.Single().TaskId).IsEqualTo(task.Id);
    }

    [Test]
    [Arguments("")]
    [Arguments("  ")]
    public async Task A_task_needs_a_title(string title)
    {
        await Assert.That(() => _tasks.CreateAsync(title)).Throws<RuleException>();
    }

    [Test]
    public async Task A_due_time_in_the_users_zone_is_stored_as_a_utc_instant_and_read_back()
    {
        var task = await _tasks.CreateAsync(Details() with { DueDate = new DateOnly(2026, 7, 3), DueTime = new TimeOnly(13, 0) });

        await Assert.That(task.DueDate).IsEqualTo(new DateOnly(2026, 7, 3));
        await Assert.That(task.DueAt).IsEqualTo(new DateTimeOffset(2026, 7, 3, 12, 0, 0, TimeSpan.Zero));
        await Assert.That(_tasks.DetailsOf(task).DueTime).IsEqualTo(new TimeOnly(13, 0));
    }

    [Test]
    public async Task A_due_time_needs_a_due_date()
    {
        await Assert.That(() => _tasks.CreateAsync(Details() with { DueTime = new TimeOnly(13, 0) })).Throws<RuleException>();
    }

    [Test]
    public async Task A_task_can_only_go_in_a_live_area()
    {
        var area = await _areas.CreateAsync("Home");
        await _areas.ArchiveAsync(area);

        await Assert.That(() => _tasks.CreateAsync("Mow the lawn", area.Id)).Throws<RuleException>();
    }

    [Test]
    public async Task Editing_logs_status_due_date_and_area_changes_but_not_other_fields()
    {
        var home = await _areas.CreateAsync("Home");
        var task = await _tasks.CreateAsync("Mow the lawn");

        await _tasks.SaveAsync(task, _tasks.DetailsOf(task) with { Title = "Mow the back lawn", Notes = "Edges too", Priority = Priority.High });
        await _tasks.SaveAsync(task, _tasks.DetailsOf(task) with
        {
            Status = WorkTaskStatus.InProgress,
            DueDate = new DateOnly(2026, 7, 4),
            DueTime = new TimeOnly(10, 30),
            AreaId = home.Id,
        });

        var activity = await _tasks.GetActivityAsync(task);
        await Assert.That(activity.Select(entry => entry.Kind)).IsEquivalentTo(
            [TaskActivityKind.Created, TaskActivityKind.StatusChanged, TaskActivityKind.DueChanged, TaskActivityKind.Moved]);
        await Assert.That(activity[1].OldValue).IsEqualTo("ToDo");
        await Assert.That(activity[1].NewValue).IsEqualTo("InProgress");
        await Assert.That(activity[2].OldValue).IsNull();
        await Assert.That(activity[2].NewValue).IsEqualTo("2026-07-04 2026-07-04T09:30:00Z");
        await Assert.That(activity[3].NewValue).IsEqualTo(home.Id.ToString());
    }

    [Test]
    public async Task Marking_done_records_when_and_reopening_clears_it()
    {
        var task = await _tasks.CreateAsync("Call the dentist");

        await _tasks.SetStatusAsync(task, WorkTaskStatus.Done);
        await Assert.That(task.CompletedAt).IsEqualTo(_time.GetUtcNow());
        await Assert.That(task.IsOpen).IsFalse();

        await _tasks.SetStatusAsync(task, WorkTaskStatus.ToDo);
        await Assert.That(task.CompletedAt).IsNull();
    }

    [Test]
    public async Task Deleting_moves_a_task_to_the_trash_and_restoring_brings_it_back()
    {
        var task = await _tasks.CreateAsync("Book a table");

        await _tasks.DeleteAsync(task);
        await Assert.That(await _tasks.FindAsync(task.Id)).IsNull();
        await Assert.That(task.DeletedAt).IsEqualTo(_time.GetUtcNow());

        await _tasks.RestoreAsync(task);
        await Assert.That((await _tasks.FindAsync(task.Id))!.Title).IsEqualTo("Book a table");
    }

    [Test]
    public async Task A_conflicting_edit_saves_nothing_and_puts_the_fields_back()
    {
        var task = await _tasks.CreateAsync("Book a table");
        _store.ChangeElsewhere(task.Id);

        await Assert.That(() => _tasks.SaveAsync(task, _tasks.DetailsOf(task) with { Title = "Book two tables", Status = WorkTaskStatus.Done }))
            .Throws<RecordConflictException>();

        await Assert.That(task.Title).IsEqualTo("Book a table");
        await Assert.That(task.Status).IsEqualTo(WorkTaskStatus.ToDo);
        await Assert.That(task.CompletedAt).IsNull();
        await Assert.That(_store.Activity.Count).IsEqualTo(1);
    }

    [Test]
    [Arguments(null)]
    [Arguments("2026-07-04")]
    [Arguments("2026-07-04 2026-07-04T09:30:00Z")]
    public async Task Due_values_in_the_log_round_trip(string? value)
    {
        var (date, at) = TaskService.DecodeDue(value);

        await Assert.That(TaskService.EncodeDue(date, at)).IsEqualTo(value);
    }

    private static TaskDetails Details() => new("Task", "", WorkTaskStatus.ToDo, Priority.None, null, null, null);
}
