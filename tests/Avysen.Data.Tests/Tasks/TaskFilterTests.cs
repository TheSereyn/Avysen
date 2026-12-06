using Avysen.Core.Areas;
using Avysen.Core.Tasks;
using Avysen.Core.Time;
using Avysen.Data.Areas;
using Avysen.Data.Tasks;
using TUnit.Assertions.Enums;

namespace Avysen.Data.Tests.Tasks;

/// <summary>Runs the task filter in SQLite against one fixed dataset and checks the exact results.</summary>
public class TaskFilterTests
{
    // Wednesday 1 July 2026.
    private static readonly DateOnly _today = new(2026, 7, 1);

    [Test]
    public async Task With_no_conditions_every_live_task_is_listed_by_due_date_with_undated_tasks_last()
    {
        await using var data = await Dataset.CreateAsync();

        var titles = await data.QueryAsync(new TaskFilter());

        await Assert.That(titles).IsEquivalentTo(
        [
            "Overdue high", "Overdue done",
            "Today date-only", "Open subtask", "Today timed",
            "Tomorrow", "In a week", "Later",
            "No date", "Cancelled", "Parent", "Done subtask", "Parent closed subtasks", "Closed subtask",
        ], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Several_values_in_a_field_mean_any_and_fields_combine_with_and()
    {
        await using var data = await Dataset.CreateAsync();

        var titles = await data.QueryAsync(new TaskFilter
        {
            Statuses = TaskFilter.OpenStatuses,
            Due = [DueCondition.Overdue, DueCondition.Today],
        });

        await Assert.That(titles).IsEquivalentTo(["Overdue high", "Today date-only", "Open subtask", "Today timed"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Next_7_days_starts_tomorrow_and_ends_a_week_from_today()
    {
        await using var data = await Dataset.CreateAsync();

        await Assert.That(await data.QueryAsync(new TaskFilter { Due = [DueCondition.Next7Days] }))
            .IsEquivalentTo(["Tomorrow", "In a week"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task After_today_matches_every_later_date()
    {
        await using var data = await Dataset.CreateAsync();

        await Assert.That(await data.QueryAsync(new TaskFilter { Due = [DueCondition.AfterToday] }))
            .IsEquivalentTo(["Tomorrow", "In a week", "Later"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task No_date_matches_undated_tasks_and_top_level_only_leaves_out_subtasks()
    {
        await using var data = await Dataset.CreateAsync();

        await Assert.That(await data.QueryAsync(new TaskFilter { Due = [DueCondition.NoDate], TopLevelOnly = true }))
            .IsEquivalentTo(["No date", "Cancelled", "Parent", "Parent closed subtasks"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_range_includes_both_ends_and_either_end_can_be_open()
    {
        await using var data = await Dataset.CreateAsync();

        await Assert.That(await data.QueryAsync(new TaskFilter { Due = [DueCondition.Between(new DateOnly(2026, 6, 30), new DateOnly(2026, 7, 2))] }))
            .IsEquivalentTo(["Overdue done", "Today date-only", "Open subtask", "Today timed", "Tomorrow"], CollectionOrdering.Matching);
        await Assert.That(await data.QueryAsync(new TaskFilter { Due = [DueCondition.Between(new DateOnly(2026, 7, 8), null)] }))
            .IsEquivalentTo(["In a week", "Later"], CollectionOrdering.Matching);
        await Assert.That(await data.QueryAsync(new TaskFilter { Due = [DueCondition.Between(null, new DateOnly(2026, 6, 28))] }))
            .IsEquivalentTo(["Overdue high"]);
    }

    [Test]
    public async Task Priorities_match_any_and_sort_highest_first_when_descending()
    {
        await using var data = await Dataset.CreateAsync();

        var titles = await data.QueryAsync(new TaskFilter
        {
            Priorities = [Priority.High, Priority.Medium],
            Sort = new TaskSort(TaskSortField.Priority, Descending: true),
        });

        await Assert.That(titles).IsEquivalentTo(["Overdue high", "In a week", "Today timed", "No date"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task An_area_matches_its_own_tasks_and_with_sub_areas_those_below_it()
    {
        await using var data = await Dataset.CreateAsync();
        var home = new TaskFilter { AreaIds = [data.Home.Id], TopLevelOnly = true, Sort = new TaskSort(TaskSortField.Created) };

        await Assert.That(await data.FindAsync(home)).IsEquivalentTo(["Overdue high", "Tomorrow", "Parent"], CollectionOrdering.Matching);
        await Assert.That(await data.FindAsync(home with { IncludeSubAreas = true }))
            .IsEquivalentTo(["Overdue high", "Today timed", "Tomorrow", "Parent"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Has_open_subtasks_matches_parents_with_at_least_one_open_subtask()
    {
        await using var data = await Dataset.CreateAsync();

        await Assert.That(await data.QueryAsync(new TaskFilter { HasOpenSubtasks = true })).IsEquivalentTo(["Parent"]);
        await Assert.That(await data.QueryAsync(new TaskFilter { HasOpenSubtasks = false, Due = [DueCondition.NoDate], TopLevelOnly = true }))
            .IsEquivalentTo(["No date", "Cancelled", "Parent closed subtasks"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Archived_tasks_are_hidden_unless_asked_for_and_deleted_tasks_never_show()
    {
        await using var data = await Dataset.CreateAsync();

        await Assert.That(await data.QueryAsync(new TaskFilter { Archived = ArchivedTasks.Only })).IsEquivalentTo(["Archived"]);
        var all = await data.QueryAsync(new TaskFilter { Archived = ArchivedTasks.Include, Due = [DueCondition.Today] });
        await Assert.That(all).IsEquivalentTo(["Today date-only", "Open subtask", "Archived", "Today timed"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Tasks_in_an_archived_area_or_its_sub_areas_are_hidden_and_come_back_unchanged()
    {
        await using var data = await Dataset.CreateAsync();
        var every = new TaskFilter { Archived = ArchivedTasks.Include, Sort = new TaskSort(TaskSortField.Created) };
        var before = await data.Store.QueryAsync(new TaskQuery(every, _today, []));

        // Archives Garden, under Home, too.
        await data.AreaService.ArchiveAsync(data.Home);

        await Assert.That(await data.QueryAsync(every)).IsEquivalentTo(
            ["Overdue done", "Today date-only", "In a week", "Later", "No date", "Cancelled", "Parent closed subtasks", "Closed subtask", "Archived"],
            CollectionOrdering.Matching);
        await Assert.That(await data.QueryAsync(new TaskFilter { AreaIds = [data.Garden.Id] })).IsEmpty();
        await Assert.That(await data.QueryAsync(new TaskFilter { Archived = ArchivedTasks.Only })).IsEquivalentTo(["Archived"]);

        await data.UnarchiveAsync(data.Home, data.Garden);

        var after = await data.Store.QueryAsync(new TaskQuery(every, _today, []));
        await Assert.That(after.Select(Fields)).IsEquivalentTo(before.Select(Fields), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Tasks_in_a_deleted_area_or_its_sub_areas_are_hidden_and_come_back_unchanged()
    {
        await using var data = await Dataset.CreateAsync();
        var every = new TaskFilter { Sort = new TaskSort(TaskSortField.Created) };
        var before = await data.Store.QueryAsync(new TaskQuery(every, _today, []));

        await data.AreaService.DeleteAsync(data.Home);

        await Assert.That(await data.QueryAsync(every)).IsEquivalentTo(
            ["Overdue done", "Today date-only", "In a week", "Later", "No date", "Cancelled", "Parent closed subtasks", "Closed subtask"],
            CollectionOrdering.Matching);
        await Assert.That(await data.QueryAsync(new TaskFilter { HasOpenSubtasks = true })).IsEmpty();

        await data.RestoreAsync(data.Home, data.Garden);

        var after = await data.Store.QueryAsync(new TaskQuery(every, _today, []));
        await Assert.That(after.Select(Fields)).IsEquivalentTo(before.Select(Fields), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Sorts_by_manual_position()
    {
        await using var data = await Dataset.CreateAsync();

        var titles = await data.QueryAsync(new TaskFilter { TopLevelOnly = true, Due = [DueCondition.NoDate], Sort = new TaskSort(TaskSortField.Manual) });

        // The dataset gives positions in reverse order of creation.
        await Assert.That(titles).IsEquivalentTo(["Parent closed subtasks", "Parent", "Cancelled", "No date"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Sorts_by_created_and_updated_time_in_either_direction()
    {
        await using var data = await Dataset.CreateAsync();
        var undated = new TaskFilter { TopLevelOnly = true, Due = [DueCondition.NoDate] };

        await Assert.That(await data.QueryAsync(undated with { Sort = new TaskSort(TaskSortField.Created, Descending: true) }))
            .IsEquivalentTo(["Parent closed subtasks", "Parent", "Cancelled", "No date"], CollectionOrdering.Matching);

        await data.TouchAsync("Cancelled");
        await Assert.That(await data.QueryAsync(undated with { Sort = new TaskSort(TaskSortField.Updated) }))
            .IsEquivalentTo(["No date", "Parent", "Parent closed subtasks", "Cancelled"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Groups_by_due_bucket_in_order()
    {
        await using var data = await Dataset.CreateAsync();

        var tasks = await data.Store.QueryAsync(new TaskQuery(new TaskFilter { TopLevelOnly = true }, _today, []));
        var groups = TaskGroups.Group(tasks, TaskGrouping.DueBucket, _today);

        await Assert.That(groups.Select(group => $"{group.Name}: {string.Join(", ", group.Tasks.Select(task => task.Title))}")).IsEquivalentTo(
        [
            "Overdue: Overdue high, Overdue done",
            "Today: Today date-only, Today timed",
            "Next 7 days: Tomorrow, In a week",
            "Later: Later",
            "No date: No date, Cancelled, Parent, Parent closed subtasks",
        ], CollectionOrdering.Matching);
    }

    /// <summary>Everything about a task that hiding its area must leave alone.</summary>
    private static string Fields(WorkTask task) =>
        $"{task.Id} {task.Title} {task.Status} {task.Priority} {task.DueDate} {task.DueAt} {task.AreaId} {task.ParentId} {task.IsArchived} {task.Revision} {task.UpdatedAt:O}";

    /// <summary>The fixed dataset: three areas and sixteen tasks, created a minute apart.</summary>
    private sealed class Dataset : IAsyncDisposable
    {
        private readonly TemporaryDatabase _database;
        private readonly Dictionary<string, WorkTask> _tasks = [];
        private long _position = 1000;

        private Dataset(TemporaryDatabase database)
        {
            _database = database;
            Store = new TaskStore(database);
        }

        public TaskStore Store { get; }

        public AreaStore Areas => new(_database);

        public AreaService AreaService => new(Areas, _database.Time);

        /// <summary>Brings archived areas back; there is no command for it until the Archive view.</summary>
        public async Task UnarchiveAsync(params Area[] areas)
        {
            var stored = new List<Area>();
            foreach (var area in areas)
            {
                var found = (await Areas.FindAsync(area.Id))!;
                found.IsArchived = false;
                stored.Add(found);
            }

            await Areas.UpdateAsync(stored);
        }

        /// <summary>Takes areas out of the trash; there is no command for it until the Trash view.</summary>
        public async Task RestoreAsync(params Area[] areas)
        {
            var stored = new List<Area>();
            foreach (var area in areas)
            {
                var found = (await Areas.FindAsync(area.Id))!;
                found.DeletedAt = null;
                stored.Add(found);
            }

            await Areas.UpdateAsync(stored);
        }

        public Area Home { get; } = new() { Name = "Home" };

        public Area Garden { get; } = new() { Name = "Garden" };

        public Area Work { get; } = new() { Name = "Work" };

        public static async Task<Dataset> CreateAsync()
        {
            var database = new TemporaryDatabase();
            await database.CreateMigrator().MigrateAsync();
            var data = new Dataset(database);
            await data.FillAsync();
            return data;
        }

        public async Task<IReadOnlyList<string>> QueryAsync(TaskFilter filter) =>
            (await Store.QueryAsync(new TaskQuery(filter, _today, filter.AreaIds))).Select(task => task.Title).ToList();

        /// <summary>Through the service, which adds sub-areas.</summary>
        public async Task<IReadOnlyList<string>> FindAsync(TaskFilter filter)
        {
            var service = new TaskService(Store, new AreaStore(_database), new UserClock(_database.Time));
            return (await service.FindAsync(filter)).Select(task => task.Title).ToList();
        }

        public async Task TouchAsync(string title)
        {
            _database.Time.Advance(TimeSpan.FromMinutes(1));
            var task = _tasks[title];
            task.Notes = "Changed";
            await Store.UpdateAsync([task], []);
        }

        public ValueTask DisposeAsync()
        {
            _database.Dispose();
            return ValueTask.CompletedTask;
        }

        private async Task FillAsync()
        {
            var areas = new AreaStore(_database);
            await areas.AddAsync(Home);
            Garden.ParentId = Home.Id;
            await areas.AddAsync(Garden);
            await areas.AddAsync(Work);

            await AddAsync("Overdue high", due: new(2026, 6, 28), priority: Priority.High, area: Home);
            await AddAsync("Overdue done", due: new(2026, 6, 30), status: WorkTaskStatus.Done, priority: Priority.Low);
            await AddAsync("Today date-only", due: _today, area: Work);
            await AddAsync("Today timed", due: _today, at: new DateTimeOffset(2026, 7, 1, 15, 0, 0, TimeSpan.Zero),
                status: WorkTaskStatus.InProgress, priority: Priority.Medium, area: Garden);
            await AddAsync("Tomorrow", due: new(2026, 7, 2), status: WorkTaskStatus.Waiting, priority: Priority.Low, area: Home);
            await AddAsync("In a week", due: new(2026, 7, 8), priority: Priority.High);
            await AddAsync("Later", due: new(2026, 7, 9));
            await AddAsync("No date", priority: Priority.Medium, area: Work);
            await AddAsync("Cancelled", status: WorkTaskStatus.Cancelled);
            var parent = await AddAsync("Parent", area: Home);
            await AddAsync("Open subtask", due: _today, area: Home, parent: parent);
            await AddAsync("Done subtask", status: WorkTaskStatus.Done, area: Home, parent: parent);
            var closedParent = await AddAsync("Parent closed subtasks", area: Work);
            await AddAsync("Closed subtask", status: WorkTaskStatus.Done, area: Work, parent: closedParent);
            var archived = await AddAsync("Archived", due: _today);
            var deleted = await AddAsync("Deleted", due: _today);

            archived.IsArchived = true;
            deleted.DeletedAt = _database.Time.GetUtcNow();
            await Store.UpdateAsync([archived, deleted], []);
        }

        private async Task<WorkTask> AddAsync(
            string title, DateOnly? due = null, DateTimeOffset? at = null, WorkTaskStatus status = WorkTaskStatus.ToDo,
            Priority priority = Priority.None, Area? area = null, WorkTask? parent = null)
        {
            _database.Time.Advance(TimeSpan.FromMinutes(1));
            var task = new WorkTask
            {
                Title = title,
                DueDate = due,
                DueAt = at,
                Status = status,
                Priority = priority,
                AreaId = area?.Id,
                ParentId = parent?.Id,
                Position = _position--,
            };
            await Store.AddAsync(task, []);
            _tasks[title] = task;
            return task;
        }
    }
}
