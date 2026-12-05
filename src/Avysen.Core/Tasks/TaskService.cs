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

    public Task<IReadOnlyList<TaskActivity>> GetActivityAsync(WorkTask task, CancellationToken cancellationToken = default) =>
        store.ListActivityAsync(task.Id, cancellationToken);

    /// <summary>Creates a task with just a title, and optionally an area.</summary>
    public Task<WorkTask> CreateAsync(string title, Guid? areaId = null, CancellationToken cancellationToken = default) =>
        CreateAsync(new TaskDetails(title, "", WorkTaskStatus.ToDo, Priority.None, null, null, areaId), cancellationToken);

    public async Task<WorkTask> CreateAsync(TaskDetails details, CancellationToken cancellationToken = default)
    {
        await CheckAreaAsync(details.AreaId, cancellationToken);
        var task = new WorkTask { Title = "" };
        Apply(task, details);
        // The ID is given when the task is added, so the entry is linked to it then.
        var created = new TaskActivity { Kind = TaskActivityKind.Created };
        await store.AddAsync(task, [created], cancellationToken);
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

    /// <summary>Saves edited fields, logging any change of status, due date or area.</summary>
    public async Task SaveAsync(WorkTask task, TaskDetails details, CancellationToken cancellationToken = default)
    {
        if (details.AreaId != task.AreaId)
        {
            await CheckAreaAsync(details.AreaId, cancellationToken);
        }

        var before = Snapshot.Of(task);
        Apply(task, details);
        await SaveWithActivityAsync(task, before, cancellationToken);
    }

    public async Task SetStatusAsync(WorkTask task, WorkTaskStatus status, CancellationToken cancellationToken = default)
    {
        var before = Snapshot.Of(task);
        SetStatus(task, status);
        await SaveWithActivityAsync(task, before, cancellationToken);
    }

    /// <summary>Moves the task to the trash.</summary>
    public async Task DeleteAsync(WorkTask task, CancellationToken cancellationToken = default)
    {
        var before = Snapshot.Of(task);
        task.DeletedAt = clock.UtcNow;
        await SaveWithActivityAsync(task, before, cancellationToken);
    }

    /// <summary>Brings a task back from the trash.</summary>
    public async Task RestoreAsync(WorkTask task, CancellationToken cancellationToken = default)
    {
        var before = Snapshot.Of(task);
        task.DeletedAt = null;
        await SaveWithActivityAsync(task, before, cancellationToken);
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

    private async Task SaveWithActivityAsync(WorkTask task, Snapshot before, CancellationToken cancellationToken)
    {
        var activity = new List<TaskActivity>();
        if (before.Status != task.Status)
        {
            activity.Add(Entry(task, TaskActivityKind.StatusChanged, before.Status.ToString(), task.Status.ToString()));
        }

        if (before.DueDate != task.DueDate || before.DueAt != task.DueAt)
        {
            activity.Add(Entry(task, TaskActivityKind.DueChanged, EncodeDue(before.DueDate, before.DueAt), EncodeDue(task.DueDate, task.DueAt)));
        }

        if (before.AreaId != task.AreaId)
        {
            activity.Add(Entry(task, TaskActivityKind.Moved, before.AreaId?.ToString(), task.AreaId?.ToString()));
        }

        try
        {
            await store.UpdateAsync(task, activity, cancellationToken);
        }
        catch
        {
            before.RestoreTo(task);
            throw;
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
