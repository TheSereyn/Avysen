using System.Globalization;
using Avysen.Core.Areas;
using Avysen.Core.Records;
using Avysen.Core.Time;

namespace Avysen.Core.Tasks;

/// <summary>Creates, edits, deletes and restores tasks, keeping their activity log.</summary>
public sealed class TaskService(ITaskStore store, IAreaStore areas, UserClock clock)
{
    public Task<WorkTask?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        store.FindAsync(id, cancellationToken);

    public Task<IReadOnlyList<WorkTask>> ListAsync(Guid? areaId = null, CancellationToken cancellationToken = default) =>
        store.ListAsync(areaId, cancellationToken);

    /// <summary>The tasks a filter matches, sorted; "today" is the user's today.</summary>
    public async Task<IReadOnlyList<WorkTask>> FindAsync(TaskFilter filter, CancellationToken cancellationToken = default)
    {
        IReadOnlyCollection<Guid> areaIds = filter.AreaIds;
        if (filter.IncludeSubAreas && areaIds.Count > 0)
        {
            var areaList = await areas.ListAsync(cancellationToken);
            areaIds = areaIds.Concat(areaIds.SelectMany(id => AreaService.DescendantsOf(id, areaList)).Select(area => area.Id)).ToHashSet();
        }

        return await store.QueryAsync(new TaskQuery(filter, clock.Today, areaIds), cancellationToken);
    }

    /// <summary>The tasks a filter matches, split into the filter's groups.</summary>
    public async Task<IReadOnlyList<TaskGroup>> FindGroupedAsync(TaskFilter filter, CancellationToken cancellationToken = default) =>
        TaskGroups.Group(await FindAsync(filter, cancellationToken), filter.Group, clock.Today);

    public Task<IReadOnlyList<WorkTask>> GetSubtasksAsync(WorkTask parent, CancellationToken cancellationToken = default) =>
        store.ListSubtasksAsync(parent.Id, cancellationToken: cancellationToken);

    public Task<IReadOnlyList<TaskActivity>> GetActivityAsync(WorkTask task, CancellationToken cancellationToken = default) =>
        store.ListActivityAsync(task.Id, cancellationToken);

    /// <summary>Creates a task with just a title, and optionally an area.</summary>
    public Task<WorkTask> CreateAsync(string title, Guid? areaId = null, CancellationToken cancellationToken = default) =>
        CreateAsync(new TaskDetails(title, "", WorkTaskStatus.ToDo, Priority.None, null, null, areaId), cancellationToken);

    public async Task<WorkTask> CreateAsync(TaskDetails details, CancellationToken cancellationToken = default)
    {
        var (task, activity) = await PrepareAsync(details, cancellationToken);
        await store.AddAsync(task, activity, cancellationToken);
        return task;
    }

    /// <summary>
    /// A new task checked against the rules, with its first activity entry, ready for a store to add.
    /// For commands that add a task together with other records in one transaction, such as
    /// processing a capture; anything else uses <see cref="CreateAsync(TaskDetails, CancellationToken)"/>.
    /// </summary>
    /// <exception cref="RuleException">The details break a rule.</exception>
    public async Task<NewTask> PrepareAsync(TaskDetails details, CancellationToken cancellationToken = default)
    {
        await CheckAreaAsync(details.AreaId, cancellationToken);
        var task = new WorkTask { Title = "", Position = NextPosition() };
        Apply(task, details);
        // The ID is given when the task is added, so the entry is linked to it then.
        return new NewTask(task, [new TaskActivity { Kind = TaskActivityKind.Created }]);
    }

    /// <summary>Adds a subtask to a top-level task. It goes in the parent's area.</summary>
    public async Task<WorkTask> CreateSubtaskAsync(WorkTask parent, string title, CancellationToken cancellationToken = default)
    {
        if (parent.IsSubtask)
        {
            throw new RuleException("Subtasks can't have subtasks of their own.");
        }

        if (await store.FindAsync(parent.Id, cancellationToken) is null)
        {
            throw new RuleException("The task no longer exists.");
        }

        var task = new WorkTask { Title = "", Position = NextPosition() };
        Apply(task, new TaskDetails(title, "", WorkTaskStatus.ToDo, Priority.None, null, null, parent.AreaId));
        task.ParentId = parent.Id;
        await store.AddAsync(task, [new TaskActivity { Kind = TaskActivityKind.Created }], cancellationToken);
        return task;
    }

    /// <summary>The task's fields as a person edits them, with the due time in the user's zone.</summary>
    public TaskDetails DetailsOf(WorkTask task) => new(
        task.Title,
        task.Notes,
        task.Status,
        task.Priority,
        task.DueDate,
        task.DueAt is { } dueAt ? TimeOnly.FromDateTime(TimeZoneRules.ToLocal(dueAt, clock.Zone).DateTime) : null,
        task.AreaId);

    /// <summary>
    /// Saves edited fields, logging any change of status, due date or area. Moving a task to another
    /// area moves its subtasks with it. Completing a task with open subtasks completes them too when
    /// <c>completeOpenSubtasks</c> is set.
    /// </summary>
    /// <exception cref="OpenSubtasksException">The task is being completed with open subtasks, and completing them wasn't confirmed; nothing was saved.</exception>
    public async Task SaveAsync(WorkTask task, TaskDetails details, bool completeOpenSubtasks = false, CancellationToken cancellationToken = default)
    {
        if (details.AreaId != task.AreaId)
        {
            if (task.IsSubtask)
            {
                throw new RuleException("A subtask is always in its parent's area.");
            }

            await CheckAreaAsync(details.AreaId, cancellationToken);
        }

        var subtasks = await SubtasksAffectedAsync(task, details.Status, details.AreaId, completeOpenSubtasks, cancellationToken);
        var changes = new Changes(task, subtasks);
        Apply(task, details);
        foreach (var subtask in subtasks)
        {
            subtask.AreaId = task.AreaId;
            if (completeOpenSubtasks && task.Status == WorkTaskStatus.Done && subtask.IsOpen)
            {
                SetStatus(subtask, WorkTaskStatus.Done);
            }
        }

        await changes.SaveAsync(store, cancellationToken);
    }

    /// <summary>Changes only the status, with the same rule for open subtasks as <see cref="SaveAsync"/>.</summary>
    /// <exception cref="OpenSubtasksException">Completing a task with open subtasks, without confirming; nothing was saved.</exception>
    public Task SetStatusAsync(WorkTask task, WorkTaskStatus status, bool completeOpenSubtasks = false, CancellationToken cancellationToken = default) =>
        SaveAsync(task, DetailsOf(task) with { Status = status }, completeOpenSubtasks, cancellationToken);

    /// <summary>Moves the task, and its subtasks, to the trash.</summary>
    public async Task DeleteAsync(WorkTask task, CancellationToken cancellationToken = default)
    {
        var subtasks = task.IsSubtask ? [] : await store.ListSubtasksAsync(task.Id, cancellationToken: cancellationToken);
        var changes = new Changes(task, subtasks);
        var now = clock.UtcNow;
        foreach (var deleted in subtasks.Prepend(task))
        {
            deleted.DeletedAt = now;
        }

        await changes.SaveAsync(store, cancellationToken);
    }

    /// <summary>Brings a task back from the trash, with the subtasks that went with it.</summary>
    public async Task RestoreAsync(WorkTask task, CancellationToken cancellationToken = default)
    {
        var deletedAt = task.DeletedAt;
        var subtasks = task.IsSubtask || deletedAt is null
            ? []
            : (await store.ListSubtasksAsync(task.Id, includingDeleted: true, cancellationToken)).Where(subtask => subtask.DeletedAt == deletedAt).ToList();
        var changes = new Changes(task, subtasks);
        foreach (var restored in subtasks.Prepend(task))
        {
            restored.DeletedAt = null;
        }

        await changes.SaveAsync(store, cancellationToken);
    }

    /// <summary>The subtasks a save must change too: all of them when the area changes, the open ones when completing.</summary>
    private async Task<IReadOnlyList<WorkTask>> SubtasksAffectedAsync(
        WorkTask task, WorkTaskStatus newStatus, Guid? newAreaId, bool completeOpenSubtasks, CancellationToken cancellationToken)
    {
        if (task.IsSubtask)
        {
            return [];
        }

        var completing = newStatus == WorkTaskStatus.Done && task.Status != WorkTaskStatus.Done;
        if (!completing && newAreaId == task.AreaId)
        {
            return [];
        }

        var subtasks = await store.ListSubtasksAsync(task.Id, cancellationToken: cancellationToken);
        var open = subtasks.Count(subtask => subtask.IsOpen);
        if (completing && open > 0 && !completeOpenSubtasks)
        {
            throw new OpenSubtasksException(open);
        }

        return subtasks;
    }

    /// <summary>Completes a task in one action, returning how to undo it.</summary>
    /// <exception cref="OpenSubtasksException">It has open subtasks and completing them wasn't confirmed; nothing was saved.</exception>
    public async Task<TaskUndo> CompleteAsync(WorkTask task, bool completeOpenSubtasks = false, CancellationToken cancellationToken = default)
    {
        var subtasks = task.IsSubtask || !completeOpenSubtasks ? [] : await store.ListSubtasksAsync(task.Id, cancellationToken: cancellationToken);
        var undo = TaskUndo.Of(subtasks.Where(subtask => subtask.IsOpen).Prepend(task));
        await SetStatusAsync(task, WorkTaskStatus.Done, completeOpenSubtasks, cancellationToken);
        return undo;
    }

    /// <summary>Moves a task to another due date, or no date, keeping its time of day; returns how to undo it.</summary>
    public async Task<TaskUndo> RescheduleAsync(WorkTask task, DateOnly? dueDate, CancellationToken cancellationToken = default)
    {
        var undo = TaskUndo.Of([task]);
        var details = DetailsOf(task);
        await SaveAsync(task, details with { DueDate = dueDate, DueTime = dueDate is null ? null : details.DueTime }, cancellationToken: cancellationToken);
        return undo;
    }

    /// <summary>
    /// Puts a task off by some days, counted from its due date or from today if that is later, so an
    /// overdue task snoozed for a day is due tomorrow. Returns how to undo it.
    /// </summary>
    public Task<TaskUndo> SnoozeAsync(WorkTask task, int days, CancellationToken cancellationToken = default)
    {
        var from = task.DueDate is { } due && due > clock.Today ? due : clock.Today;
        return RescheduleAsync(task, from.AddDays(days), cancellationToken);
    }

    /// <summary>
    /// Puts back the status and due date the tasks had before a quick action, in one save that is
    /// logged like any other. Tasks deleted since are left alone.
    /// </summary>
    public async Task UndoAsync(TaskUndo undo, CancellationToken cancellationToken = default)
    {
        var tasks = new List<(WorkTask Task, TaskUndo.Previous Previous)>();
        foreach (var previous in undo.Tasks)
        {
            if (await store.FindAsync(previous.Id, cancellationToken) is { } current)
            {
                tasks.Add((current, previous));
            }
        }

        if (tasks.Count == 0)
        {
            return;
        }

        var changes = new Changes(tasks[0].Task, tasks.Skip(1).Select(entry => entry.Task).ToList());
        foreach (var (task, previous) in tasks)
        {
            SetStatus(task, previous.Status);
            task.DueDate = previous.DueDate;
            task.DueAt = previous.DueAt;
        }

        await changes.SaveAsync(store, cancellationToken);
    }

    /// <summary>Text for a due value in the activity log: an ISO date, then the UTC instant if there is a time.</summary>
    public static string? EncodeDue(DateOnly? date, DateTimeOffset? at) => date switch
    {
        null => null,
        { } day when at is { } instant => $"{day:yyyy-MM-dd} {instant.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}",
        { } day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
    };

    public static (DateOnly? Date, DateTimeOffset? At) DecodeDue(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return (null, null);
        }

        var parts = value.Split(' ');
        var date = DateOnly.ParseExact(parts[0], "yyyy-MM-dd", CultureInfo.InvariantCulture);
        DateTimeOffset? at = parts.Length > 1 ? DateTimeOffset.Parse(parts[1], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal) : null;
        return (date, at);
    }

    /// <summary>Positions follow the clock, so a new task goes after every existing one.</summary>
    private long NextPosition() => clock.UtcNow.UtcTicks;

    private void Apply(WorkTask task, TaskDetails details)
    {
        var title = details.Title.Trim();
        if (title.Length == 0)
        {
            throw new RuleException("A task needs a title.");
        }

        if (title.Length > WorkTask.TitleMaxLength)
        {
            throw new RuleException($"A task's title can be at most {WorkTask.TitleMaxLength} characters.");
        }

        if (details.DueTime is not null && details.DueDate is null)
        {
            throw new RuleException("A due time needs a due date.");
        }

        task.Title = title;
        task.Notes = details.Notes.Trim();
        task.Priority = details.Priority;
        task.DueDate = details.DueDate;
        task.DueAt = details.DueDate is { } date && details.DueTime is { } time ? clock.ToInstant(date, time) : null;
        task.AreaId = details.AreaId;
        SetStatus(task, details.Status);
    }

    private void SetStatus(WorkTask task, WorkTaskStatus status)
    {
        if (status == task.Status)
        {
            return;
        }

        task.Status = status;
        task.CompletedAt = status == WorkTaskStatus.Done ? clock.UtcNow : null;
    }

    /// <summary>
    /// Tasks about to change in one save. It remembers their fields first, so it can log what changed
    /// and put every task back if the save fails.
    /// </summary>
    private sealed class Changes(WorkTask task, IReadOnlyList<WorkTask> others)
    {
        private readonly List<(WorkTask Task, Snapshot Before)> _tasks =
            others.Prepend(task).Select(changed => (changed, Snapshot.Of(changed))).ToList();

        public async Task SaveAsync(ITaskStore store, CancellationToken cancellationToken)
        {
            var changed = _tasks.Where(entry => entry.Before != Snapshot.Of(entry.Task)).ToList();
            var activity = changed.SelectMany(entry => ActivityFor(entry.Task, entry.Before)).ToList();
            try
            {
                await store.UpdateAsync(changed.Count == 0 ? [_tasks[0].Task] : changed.Select(entry => entry.Task).ToList(), activity, cancellationToken);
            }
            catch
            {
                foreach (var (changedTask, before) in _tasks)
                {
                    before.RestoreTo(changedTask);
                }

                throw;
            }
        }

        private static IEnumerable<TaskActivity> ActivityFor(WorkTask task, Snapshot before)
        {
            if (before.Status != task.Status)
            {
                yield return Entry(task, TaskActivityKind.StatusChanged, before.Status.ToString(), task.Status.ToString());
            }

            if (before.DueDate != task.DueDate || before.DueAt != task.DueAt)
            {
                yield return Entry(task, TaskActivityKind.DueChanged, EncodeDue(before.DueDate, before.DueAt), EncodeDue(task.DueDate, task.DueAt));
            }

            if (before.AreaId != task.AreaId)
            {
                yield return Entry(task, TaskActivityKind.Moved, before.AreaId?.ToString(), task.AreaId?.ToString());
            }
        }
    }

    private static TaskActivity Entry(WorkTask task, TaskActivityKind kind, string? oldValue, string? newValue) =>
        new() { TaskId = task.Id, Kind = kind, OldValue = oldValue, NewValue = newValue };

    private async Task CheckAreaAsync(Guid? areaId, CancellationToken cancellationToken)
    {
        if (areaId is { } id && (await areas.ListAsync(cancellationToken)).All(area => area.Id != id))
        {
            throw new RuleException("That area no longer exists.");
        }
    }

    /// <summary>The edited fields as they were, to log changes and to put back if saving fails.</summary>
    private sealed record Snapshot(
        string Title, string Notes, WorkTaskStatus Status, Priority Priority, DateOnly? DueDate, DateTimeOffset? DueAt,
        Guid? AreaId, DateTimeOffset? CompletedAt, DateTimeOffset? DeletedAt)
    {
        public static Snapshot Of(WorkTask task) => new(
            task.Title, task.Notes, task.Status, task.Priority, task.DueDate, task.DueAt, task.AreaId, task.CompletedAt, task.DeletedAt);

        public void RestoreTo(WorkTask task)
        {
            task.Title = Title;
            task.Notes = Notes;
            task.Status = Status;
            task.Priority = Priority;
            task.DueDate = DueDate;
            task.DueAt = DueAt;
            task.AreaId = AreaId;
            task.CompletedAt = CompletedAt;
            task.DeletedAt = DeletedAt;
        }
    }
}
