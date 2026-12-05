using Avysen.Core.Areas;
using Avysen.Core.Records;
using Avysen.Core.Tasks;
using Avysen.Data.Areas;
using Avysen.Data.Tasks;

namespace Avysen.Data.Tests.Tasks;

public class TaskStoreTests
{
    [Test]
    public async Task Adds_a_task_with_its_activity_and_reads_every_field_back()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new TaskStore(database);
        var area = new Area { Name = "Home" };
        await new AreaStore(database).AddAsync(area);
        var task = new WorkTask
        {
            Title = "Mow the lawn",
            Notes = "Edges too",
            Status = WorkTaskStatus.Waiting,
            Priority = Priority.High,
            DueDate = new DateOnly(2026, 7, 4),
            DueAt = new DateTimeOffset(2026, 7, 4, 9, 30, 0, TimeSpan.Zero),
            AreaId = area.Id,
        };

        await store.AddAsync(task, [new TaskActivity { Kind = TaskActivityKind.Created }]);

        var stored = await store.FindAsync(task.Id);
        await Assert.That(stored!.Title).IsEqualTo("Mow the lawn");
        await Assert.That(stored.Notes).IsEqualTo("Edges too");
        await Assert.That(stored.Status).IsEqualTo(WorkTaskStatus.Waiting);
        await Assert.That(stored.Priority).IsEqualTo(Priority.High);
        await Assert.That(stored.DueDate).IsEqualTo(new DateOnly(2026, 7, 4));
        await Assert.That(stored.DueAt).IsEqualTo(task.DueAt);
        await Assert.That(stored.AreaId).IsEqualTo(area.Id);
        var activity = await store.ListActivityAsync(task.Id);
        await Assert.That(activity.Single().Kind).IsEqualTo(TaskActivityKind.Created);
        await Assert.That(activity.Single().TaskId).IsEqualTo(task.Id);
    }

    [Test]
    public async Task Status_and_priority_are_stored_as_their_fixed_numbers()
    {
        using var database = await MigratedDatabaseAsync();
        await new TaskStore(database).AddAsync(new WorkTask { Title = "T", Status = WorkTaskStatus.Done, Priority = Priority.Medium }, []);

        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT Status || ',' || Priority FROM Tasks").Single()).IsEqualTo("3,2");
    }

    [Test]
    public async Task Lists_live_tasks_oldest_first_and_by_area()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new TaskStore(database);
        var area = new Area { Name = "Home" };
        await new AreaStore(database).AddAsync(area);
        var first = new WorkTask { Title = "First" };
        var inArea = new WorkTask { Title = "In area", AreaId = area.Id };
        var deleted = new WorkTask { Title = "Deleted" };
        foreach (var task in new[] { first, inArea, deleted })
        {
            database.Time.Advance(TimeSpan.FromSeconds(1));
            await store.AddAsync(task, []);
        }

        deleted.DeletedAt = database.Time.GetUtcNow();
        await store.UpdateAsync([deleted], []);

        await Assert.That((await store.ListAsync()).Select(task => task.Title)).IsEquivalentTo(["First", "In area"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That((await store.ListAsync(area.Id)).Select(task => task.Title)).IsEquivalentTo(["In area"]);
        await Assert.That(await store.FindAsync(deleted.Id)).IsNull();
    }

    [Test]
    public async Task A_conflicting_update_saves_neither_the_task_nor_its_activity()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new TaskStore(database);
        var task = new WorkTask { Title = "Call" };
        await store.AddAsync(task, [new TaskActivity { Kind = TaskActivityKind.Created }]);
        var stale = (await store.FindAsync(task.Id))!;
        task.Title = "Call back";
        await store.UpdateAsync([task], []);

        stale.Status = WorkTaskStatus.Done;
        var change = new TaskActivity { TaskId = task.Id, Kind = TaskActivityKind.StatusChanged, OldValue = "ToDo", NewValue = "Done" };

        await Assert.That(() => store.UpdateAsync([stale], [change])).Throws<RecordConflictException>();
        await Assert.That((await store.FindAsync(task.Id))!.Status).IsEqualTo(WorkTaskStatus.ToDo);
        await Assert.That((await store.ListActivityAsync(task.Id)).Count).IsEqualTo(1);
    }

    [Test]
    public async Task A_task_in_the_trash_keeps_its_activity()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new TaskStore(database);
        var task = new WorkTask { Title = "Call" };
        await store.AddAsync(task, [new TaskActivity { Kind = TaskActivityKind.Created }]);

        task.DeletedAt = database.Time.GetUtcNow();
        await store.UpdateAsync([task], []);

        await Assert.That((await store.ListActivityAsync(task.Id)).Count).IsEqualTo(1);
    }

    [Test]
    public async Task Activity_saved_together_reads_back_in_the_order_it_happens()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new TaskStore(database);
        var task = new WorkTask { Title = "Call" };
        await store.AddAsync(task, [new TaskActivity { Kind = TaskActivityKind.Created }]);

        task.Status = WorkTaskStatus.Done;
        await store.UpdateAsync([task], [
            new TaskActivity { TaskId = task.Id, Kind = TaskActivityKind.Moved },
            new TaskActivity { TaskId = task.Id, Kind = TaskActivityKind.DueChanged },
            new TaskActivity { TaskId = task.Id, Kind = TaskActivityKind.StatusChanged },
        ]);

        await Assert.That((await store.ListActivityAsync(task.Id)).Select(entry => entry.Kind)).IsEquivalentTo(
            [TaskActivityKind.Created, TaskActivityKind.StatusChanged, TaskActivityKind.DueChanged, TaskActivityKind.Moved],
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Lists_subtasks_under_their_parent_and_not_at_the_top_level()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new TaskStore(database);
        var parent = new WorkTask { Title = "Paint the shed" };
        await store.AddAsync(parent, []);
        var live = new WorkTask { Title = "Buy paint", ParentId = parent.Id };
        var trashed = new WorkTask { Title = "Old idea", ParentId = parent.Id };
        await store.AddAsync(live, []);
        await store.AddAsync(trashed, []);
        trashed.DeletedAt = database.Time.GetUtcNow();
        await store.UpdateAsync([trashed], []);

        await Assert.That((await store.ListAsync()).Select(task => task.Title)).IsEquivalentTo(["Paint the shed"]);
        await Assert.That((await store.ListSubtasksAsync(parent.Id)).Select(task => task.Title)).IsEquivalentTo(["Buy paint"]);
        await Assert.That((await store.ListSubtasksAsync(parent.Id, includingDeleted: true)).Count).IsEqualTo(2);
    }

    [Test]
    public async Task A_parent_task_must_exist()
    {
        using var database = await MigratedDatabaseAsync();

        await Assert.That(() => new TaskStore(database).AddAsync(new WorkTask { Title = "Orphan", ParentId = Guid.CreateVersion7() }, []))
            .Throws<Microsoft.EntityFrameworkCore.DbUpdateException>();
    }

    [Test]
    public async Task Several_tasks_update_in_one_transaction()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new TaskStore(database);
        var parent = new WorkTask { Title = "Paint the shed" };
        await store.AddAsync(parent, []);
        var subtask = new WorkTask { Title = "Buy paint", ParentId = parent.Id };
        await store.AddAsync(subtask, []);
        var staleSubtask = (await store.ListSubtasksAsync(parent.Id)).Single();
        subtask.Title = "Buy white paint";
        await store.UpdateAsync([subtask], []);

        parent.Status = WorkTaskStatus.Done;
        staleSubtask.Status = WorkTaskStatus.Done;

        await Assert.That(() => store.UpdateAsync([parent, staleSubtask], [])).Throws<RecordConflictException>();
        await Assert.That((await store.FindAsync(parent.Id))!.Status).IsEqualTo(WorkTaskStatus.ToDo);
    }

    private static async Task<TemporaryDatabase> MigratedDatabaseAsync()
    {
        var database = new TemporaryDatabase();
        await database.CreateMigrator().MigrateAsync();
        return database;
    }
}
