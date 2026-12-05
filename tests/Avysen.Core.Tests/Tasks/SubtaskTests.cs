using Avysen.Core.Areas;
using Avysen.Core.Records;
using Avysen.Core.Tasks;
using Avysen.Core.Tests.Areas;
using Avysen.Core.Time;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.Core.Tests.Tasks;

public class SubtaskTests
{
    private readonly MemoryTaskStore _store = new();
    private readonly MemoryAreaStore _areaStore = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.Zero));
    private readonly TaskService _tasks;
    private readonly AreaService _areas;

    public SubtaskTests()
    {
        _tasks = new TaskService(_store, _areaStore, new UserClock(_time));
        _areas = new AreaService(_areaStore, _time);
    }

    [Test]
    public async Task A_subtask_goes_under_its_parent_in_the_parents_area()
    {
        var home = await _areas.CreateAsync("Home");
        var parent = await _tasks.CreateAsync("Paint the shed", home.Id);

        var subtask = await _tasks.CreateSubtaskAsync(parent, "Buy paint");

        await Assert.That(subtask.ParentId).IsEqualTo(parent.Id);
        await Assert.That(subtask.AreaId).IsEqualTo(home.Id);
        await Assert.That((await _tasks.GetSubtasksAsync(parent)).Single().Title).IsEqualTo("Buy paint");
        await Assert.That((await _tasks.ListAsync()).Select(task => task.Title)).IsEquivalentTo(["Paint the shed"]);
    }

    [Test]
    public async Task Subtasks_are_one_level_deep()
    {
        var parent = await _tasks.CreateAsync("Paint the shed");
        var subtask = await _tasks.CreateSubtaskAsync(parent, "Buy paint");

        await Assert.That(() => _tasks.CreateSubtaskAsync(subtask, "Choose a colour")).Throws<RuleException>();
    }

    [Test]
    public async Task Completing_a_parent_with_open_subtasks_asks_first_and_saves_nothing()
    {
        var parent = await _tasks.CreateAsync("Paint the shed");
        await _tasks.CreateSubtaskAsync(parent, "Buy paint");
        var done = await _tasks.CreateSubtaskAsync(parent, "Sand the walls");
        await _tasks.SetStatusAsync(done, WorkTaskStatus.Done);
        await _tasks.CreateSubtaskAsync(parent, "Prime");

        var asked = await Assert.That(() => _tasks.SetStatusAsync(parent, WorkTaskStatus.Done)).Throws<OpenSubtasksException>();

        await Assert.That(asked!.OpenSubtasks).IsEqualTo(2);
        await Assert.That(parent.Status).IsEqualTo(WorkTaskStatus.ToDo);
        await Assert.That((await _tasks.FindAsync(parent.Id))!.Status).IsEqualTo(WorkTaskStatus.ToDo);
    }

    [Test]
    public async Task Confirming_completes_the_parent_and_every_open_subtask_with_a_log_entry_each()
    {
        var parent = await _tasks.CreateAsync("Paint the shed");
        var buy = await _tasks.CreateSubtaskAsync(parent, "Buy paint");
        var skip = await _tasks.CreateSubtaskAsync(parent, "Hire a painter");
        await _tasks.SetStatusAsync(skip, WorkTaskStatus.Cancelled);

        await _tasks.SetStatusAsync(parent, WorkTaskStatus.Done, completeOpenSubtasks: true);

        var subtasks = await _tasks.GetSubtasksAsync(parent);
        await Assert.That(subtasks.Single(task => task.Id == buy.Id).Status).IsEqualTo(WorkTaskStatus.Done);
        await Assert.That(subtasks.Single(task => task.Id == skip.Id).Status).IsEqualTo(WorkTaskStatus.Cancelled);
        await Assert.That((await _tasks.FindAsync(parent.Id))!.Status).IsEqualTo(WorkTaskStatus.Done);
        await Assert.That((await _tasks.GetActivityAsync(buy)).Last().NewValue).IsEqualTo("Done");
    }

    [Test]
    public async Task A_parent_whose_subtasks_are_all_closed_completes_without_asking()
    {
        var parent = await _tasks.CreateAsync("Paint the shed");
        var subtask = await _tasks.CreateSubtaskAsync(parent, "Buy paint");
        await _tasks.SetStatusAsync(subtask, WorkTaskStatus.Done);

        await _tasks.SetStatusAsync(parent, WorkTaskStatus.Done);

        await Assert.That((await _tasks.FindAsync(parent.Id))!.Status).IsEqualTo(WorkTaskStatus.Done);
    }

    [Test]
    public async Task Moving_a_task_moves_its_subtasks_and_logs_each_move()
    {
        var home = await _areas.CreateAsync("Home");
        var parent = await _tasks.CreateAsync("Paint the shed");
        var subtask = await _tasks.CreateSubtaskAsync(parent, "Buy paint");

        await _tasks.SaveAsync(parent, _tasks.DetailsOf(parent) with { AreaId = home.Id });

        var moved = (await _tasks.GetSubtasksAsync(parent)).Single();
        await Assert.That(moved.AreaId).IsEqualTo(home.Id);
        await Assert.That((await _tasks.GetActivityAsync(subtask)).Last().Kind).IsEqualTo(TaskActivityKind.Moved);
    }

    [Test]
    public async Task A_subtask_cant_move_to_another_area_on_its_own()
    {
        var home = await _areas.CreateAsync("Home");
        var parent = await _tasks.CreateAsync("Paint the shed");
        var subtask = await _tasks.CreateSubtaskAsync(parent, "Buy paint");

        await Assert.That(() => _tasks.SaveAsync(subtask, _tasks.DetailsOf(subtask) with { AreaId = home.Id })).Throws<RuleException>();
    }

    [Test]
    public async Task A_conflicting_move_saves_neither_the_parent_nor_its_subtasks()
    {
        var home = await _areas.CreateAsync("Home");
        var parent = await _tasks.CreateAsync("Paint the shed");
        var subtask = await _tasks.CreateSubtaskAsync(parent, "Buy paint");
        _store.ChangeElsewhere(parent.Id);

        await Assert.That(() => _tasks.SaveAsync(parent, _tasks.DetailsOf(parent) with { AreaId = home.Id })).Throws<RecordConflictException>();

        await Assert.That(parent.AreaId).IsNull();
        await Assert.That((await _tasks.FindAsync(parent.Id))!.AreaId).IsNull();
        await Assert.That((await _tasks.FindAsync(subtask.Id))!.AreaId).IsNull();
    }

    [Test]
    public async Task Deleting_a_parent_trashes_its_subtasks_and_undo_restores_only_those()
    {
        var parent = await _tasks.CreateAsync("Paint the shed");
        var earlier = await _tasks.CreateSubtaskAsync(parent, "Old idea");
        await _tasks.DeleteAsync(earlier);
        _time.Advance(TimeSpan.FromMinutes(1));
        await _tasks.CreateSubtaskAsync(parent, "Buy paint");

        await _tasks.DeleteAsync(parent);
        await Assert.That(_store.All.All(task => task.DeletedAt is not null)).IsTrue();

        await _tasks.RestoreAsync(parent);
        await Assert.That((await _tasks.GetSubtasksAsync(parent)).Select(task => task.Title)).IsEquivalentTo(["Buy paint"]);
    }
}
