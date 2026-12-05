using Avysen.Core.Areas;
using Avysen.Core.Tasks;
using Avysen.Core.Tests.Areas;
using Avysen.Core.Time;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;

namespace Avysen.Core.Tests.Tasks;

public class TaskFilterServiceTests
{
    private readonly MemoryTaskStore _store = new();
    private readonly MemoryAreaStore _areaStore = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 6, 30, 23, 30, 0, TimeSpan.Zero));
    private readonly TaskService _tasks;
    private readonly AreaService _areas;

    public TaskFilterServiceTests()
    {
        _time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/London"));
        _tasks = new TaskService(_store, _areaStore, new UserClock(_time));
        _areas = new AreaService(_areaStore, _time);
    }

    [Test]
    public async Task Today_is_the_users_today()
    {
        // 23:30 UTC on 30 June is 00:30 on 1 July in London.
        await _tasks.CreateAsync(Details("Due 1 July", new DateOnly(2026, 7, 1)));
        await _tasks.CreateAsync(Details("Due 30 June", new DateOnly(2026, 6, 30)));

        var today = await _tasks.FindAsync(new TaskFilter { Due = [DueCondition.Today] });
        var overdue = await _tasks.FindAsync(new TaskFilter { Due = [DueCondition.Overdue] });

        await Assert.That(today.Select(task => task.Title)).IsEquivalentTo(["Due 1 July"]);
        await Assert.That(overdue.Select(task => task.Title)).IsEquivalentTo(["Due 30 June"]);
    }

    [Test]
    public async Task Including_sub_areas_adds_areas_at_every_depth()
    {
        var home = await _areas.CreateAsync("Home");
        var garden = await _areas.CreateAsync("Garden", home.Id);
        var shed = await _areas.CreateAsync("Shed", garden.Id);
        var work = await _areas.CreateAsync("Work");
        foreach (var area in new[] { home, garden, shed, work })
        {
            await _tasks.CreateAsync($"In {area.Name}", area.Id);
        }

        var only = await _tasks.FindAsync(new TaskFilter { AreaIds = [garden.Id] });
        var below = await _tasks.FindAsync(new TaskFilter { AreaIds = [garden.Id], IncludeSubAreas = true });

        await Assert.That(only.Select(task => task.Title)).IsEquivalentTo(["In Garden"]);
        await Assert.That(below.Select(task => task.Title)).IsEquivalentTo(["In Garden", "In Shed"]);
    }

    [Test]
    public async Task New_tasks_are_positioned_after_existing_ones()
    {
        var first = await _tasks.CreateAsync("First");
        _time.Advance(TimeSpan.FromMilliseconds(1));
        var second = await _tasks.CreateAsync("Second");
        _time.Advance(TimeSpan.FromMilliseconds(1));
        var sub = await _tasks.CreateSubtaskAsync(first, "Sub");

        await Assert.That(first.Position).IsLessThan(second.Position);
        await Assert.That(second.Position).IsLessThan(sub.Position);
    }

    [Test]
    public async Task Groups_by_status_in_status_order_and_by_priority_highest_first()
    {
        var today = new DateOnly(2026, 7, 1);
        WorkTask[] tasks =
        [
            new() { Title = "a", Status = WorkTaskStatus.Done, Priority = Priority.Low },
            new() { Title = "b", Status = WorkTaskStatus.ToDo, Priority = Priority.High },
            new() { Title = "c", Status = WorkTaskStatus.Waiting, Priority = Priority.None },
            new() { Title = "d", Status = WorkTaskStatus.ToDo, Priority = Priority.Low },
        ];

        var byStatus = TaskGroups.Group(tasks, TaskGrouping.Status, today);
        var byPriority = TaskGroups.Group(tasks, TaskGrouping.Priority, today);

        await Assert.That(byStatus.Select(group => $"{group.Name}:{string.Concat(group.Tasks.Select(task => task.Title))}"))
            .IsEquivalentTo(["To do:bd", "Waiting:c", "Done:a"], CollectionOrdering.Matching);
        await Assert.That(byPriority.Select(group => $"{group.Name}:{string.Concat(group.Tasks.Select(task => task.Title))}"))
            .IsEquivalentTo(["High:b", "Low:ad", "None:c"], CollectionOrdering.Matching);
        await Assert.That(TaskGroups.Group(tasks, TaskGrouping.None, today).Single().Tasks.Count).IsEqualTo(4);
        await Assert.That(TaskGroups.Group([], TaskGrouping.None, today)).IsEmpty();
    }

    [Test]
    [Arguments("2026-06-30", DueBucket.Overdue)]
    [Arguments("2026-07-01", DueBucket.Today)]
    [Arguments("2026-07-02", DueBucket.Next7Days)]
    [Arguments("2026-07-08", DueBucket.Next7Days)]
    [Arguments("2026-07-09", DueBucket.Later)]
    [Arguments(null, DueBucket.NoDate)]
    public async Task Due_buckets_match_the_due_conditions(string? due, DueBucket expected)
    {
        var task = new WorkTask { Title = "t", DueDate = due is null ? null : DateOnly.Parse(due) };

        await Assert.That(TaskGroups.BucketOf(task, new DateOnly(2026, 7, 1))).IsEqualTo(expected);
    }

    private static TaskDetails Details(string title, DateOnly due) => new(title, "", WorkTaskStatus.ToDo, Priority.None, due, null, null);
}
