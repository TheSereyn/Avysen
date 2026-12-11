using System.Text.Json;
using Avysen.Core.Records;
using Avysen.Core.Tasks;

namespace Avysen.UI.Tests.Tasks;

/// <summary>A task store in memory that hands out copies and checks revisions like the real one.</summary>
internal sealed class MemoryTaskStore : ITaskStore
{
    private readonly Dictionary<Guid, WorkTask> _tasks = [];

    public List<TaskActivity> Activity { get; } = [];

    public IEnumerable<WorkTask> All => _tasks.Values.Select(Copy);

    /// <summary>When set, reads take what is stored at once but return only when it completes, as a slow read would.</summary>
    public TaskCompletionSource? HoldReads { get; set; }

    public async Task<WorkTask?> FindAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var found = _tasks.TryGetValue(id, out var task) && Live(task) ? Copy(task) : null;
        if (HoldReads is { } hold)
        {
            await hold.Task;
        }

        return found;
    }

    public async Task<IReadOnlyList<WorkTask>> QueryAsync(TaskQuery query, CancellationToken cancellationToken = default)
    {
        var found = Query(query);
        if (HoldReads is { } hold)
        {
            await hold.Task;
        }

        return found;
    }

    public Task<IReadOnlyList<WorkTask>> ListAsync(Guid? areaId = null, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<WorkTask>>(_tasks.Values
            .Where(task => Live(task) && task.ParentId is null && (areaId is null || task.AreaId == areaId))
            .OrderBy(task => task.Id)
            .Select(Copy)
            .ToList());

    /// <summary>The filter's conditions in memory, sorted by due date or creation; the real translation is tested in Data.</summary>
    private IReadOnlyList<WorkTask> Query(TaskQuery query)
    {
        var filter = query.Filter;
        var matches = _tasks.Values.Where(task =>
            task.DeletedAt is null
            && (filter.Archived == ArchivedTasks.Include || task.IsArchived == (filter.Archived == ArchivedTasks.Only))
            && (!filter.TopLevelOnly || task.ParentId is null)
            && (filter.Statuses.Count == 0 || filter.Statuses.Contains(task.Status))
            && (filter.Priorities.Count == 0 || filter.Priorities.Contains(task.Priority))
            && (query.AreaIds.Count == 0 || (task.AreaId is { } areaId && query.AreaIds.Contains(areaId)))
            && (filter.Due.Count == 0 || filter.Due.Any(condition => condition.DatesFrom(query.Today) is var (from, to)
                ? task.DueDate is { } due && (from is null || due >= from) && (to is null || due <= to)
                : task.DueDate is null))
            && (filter.HasOpenSubtasks is not { } has
                || _tasks.Values.Any(subtask => subtask.ParentId == task.Id && subtask.DeletedAt is null && subtask.IsOpen) == has));
        var sorted = filter.Sort.Field == TaskSortField.DueDate
            ? matches.OrderBy(task => task.DueDate is null).ThenBy(task => task.DueDate).ThenBy(task => task.DueAt is not null).ThenBy(task => task.DueAt).ThenBy(task => task.Id)
            : matches.OrderBy(task => task.Id);
        return sorted.Select(Copy).ToList();
    }

    public Task<IReadOnlyList<WorkTask>> ListSubtasksAsync(Guid parentId, bool includingDeleted = false, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<WorkTask>>(_tasks.Values
            .Where(task => task.ParentId == parentId && !task.IsArchived && (includingDeleted || task.DeletedAt is null))
            .OrderBy(task => task.Id)
            .Select(Copy)
            .ToList());

    public Task AddAsync(WorkTask task, IReadOnlyCollection<TaskActivity> activity, CancellationToken cancellationToken = default)
    {
        task.Id = Guid.CreateVersion7();
        task.Revision = 1;
        _tasks[task.Id] = Copy(task);
        foreach (var entry in activity)
        {
            entry.Id = Guid.CreateVersion7();
            entry.TaskId = task.Id;
            Activity.Add(entry);
        }

        return Task.CompletedTask;
    }

    public Task UpdateAsync(IReadOnlyCollection<WorkTask> tasks, IReadOnlyCollection<TaskActivity> activity, CancellationToken cancellationToken = default)
    {
        if (tasks.FirstOrDefault(task => !_tasks.TryGetValue(task.Id, out var stored) || stored.Revision != task.Revision) is { } stale)
        {
            throw new RecordConflictException(nameof(WorkTask), stale.Id);
        }

        foreach (var task in tasks)
        {
            task.Revision++;
            _tasks[task.Id] = Copy(task);
        }

        foreach (var entry in activity)
        {
            entry.Id = Guid.CreateVersion7();
            Activity.Add(entry);
        }
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TaskActivity>> ListActivityAsync(Guid taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TaskActivity>>(Activity.Where(entry => entry.TaskId == taskId).ToList());

    /// <summary>Changes a stored task behind the caller's back, as another window would.</summary>
    public void ChangeElsewhere(Guid id) => _tasks[id].Revision++;

    private static bool Live(WorkTask task) => !task.IsArchived && task.DeletedAt is null;

    private static WorkTask Copy(WorkTask task) => JsonSerializer.Deserialize<WorkTask>(JsonSerializer.Serialize(task))!;
}
