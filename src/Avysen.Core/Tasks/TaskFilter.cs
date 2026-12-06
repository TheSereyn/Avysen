namespace Avysen.Core.Tasks;

/// <summary>
/// The typed task filter every list, board, embed and widget uses. Conditions on different fields
/// combine with AND; several values in one field mean any of them. An empty field doesn't filter.
/// Deleted tasks, and tasks in an archived or deleted area, are never included.
/// </summary>
public sealed record TaskFilter
{
    public IReadOnlyCollection<WorkTaskStatus> Statuses { get; init; } = [];

    public IReadOnlyCollection<Priority> Priorities { get; init; } = [];

    public IReadOnlyCollection<DueCondition> Due { get; init; } = [];

    public IReadOnlyCollection<Guid> AreaIds { get; init; } = [];

    /// <summary>With <see cref="AreaIds"/>, also match tasks in the sub-areas of those areas, at any depth.</summary>
    public bool IncludeSubAreas { get; init; }

    /// <summary>True for tasks with at least one open subtask, false for tasks with none, null for either.</summary>
    public bool? HasOpenSubtasks { get; init; }

    public ArchivedTasks Archived { get; init; } = ArchivedTasks.Hide;

    /// <summary>Leave out subtasks, for lists that show them under their parent.</summary>
    public bool TopLevelOnly { get; init; }

    public TaskSort Sort { get; init; } = new(TaskSortField.DueDate);

    public TaskGrouping Group { get; init; } = TaskGrouping.None;

    /// <summary>The statuses that count as open.</summary>
    public static IReadOnlyCollection<WorkTaskStatus> OpenStatuses { get; } =
        [WorkTaskStatus.ToDo, WorkTaskStatus.InProgress, WorkTaskStatus.Waiting];
}

/// <summary>A condition on the due date, in the user's zone.</summary>
public sealed record DueCondition(DueKind Kind, DateOnly? From = null, DateOnly? To = null)
{
    /// <summary>Due before today.</summary>
    public static DueCondition Overdue { get; } = new(DueKind.Overdue);

    public static DueCondition Today { get; } = new(DueKind.Today);

    /// <summary>Due after today and at most seven days from today, so it never overlaps <see cref="Today"/>.</summary>
    public static DueCondition Next7Days { get; } = new(DueKind.Next7Days);

    /// <summary>Due on any day after today.</summary>
    public static DueCondition AfterToday { get; } = new(DueKind.AfterToday);

    public static DueCondition NoDate { get; } = new(DueKind.NoDate);

    /// <summary>Due on or between two dates; either end can be open.</summary>
    public static DueCondition Between(DateOnly? from, DateOnly? to) => new(DueKind.Range, from, to);

    /// <summary>The dates this condition matches, given today: null ends are open. Null for no date.</summary>
    public (DateOnly? From, DateOnly? To)? DatesFrom(DateOnly today) => Kind switch
    {
        DueKind.Overdue => (null, today.AddDays(-1)),
        DueKind.Today => (today, today),
        DueKind.Next7Days => (today.AddDays(1), today.AddDays(7)),
        DueKind.AfterToday => (today.AddDays(1), null),
        DueKind.Range => (From, To),
        _ => null,
    };
}

public enum DueKind
{
    Overdue,
    Today,
    Next7Days,
    NoDate,
    Range,
    AfterToday,
}

public enum ArchivedTasks
{
    /// <summary>Leave archived tasks out, as everywhere by default.</summary>
    Hide,

    /// <summary>Only archived tasks, for the Archive view.</summary>
    Only,

    /// <summary>Archived and not archived alike.</summary>
    Include,
}

/// <summary>
/// The order of results. Tasks without a due date always come last when sorting by due date, and
/// ties are broken by creation, so the order is stable.
/// </summary>
public sealed record TaskSort(TaskSortField Field, bool Descending = false);

public enum TaskSortField
{
    /// <summary>By due date, date-only tasks before timed ones on the same day, then by time.</summary>
    DueDate,

    Priority,

    /// <summary>By each task's position, set when it is created and changed when it is dragged.</summary>
    Manual,

    Created,

    Updated,
}

public enum TaskGrouping
{
    None,
    Status,
    Priority,
    DueBucket,
}

/// <summary>
/// A filter with "today" and the area IDs resolved, ready for the store to run. <c>AreaIds</c> has
/// sub-areas already added, and is empty for any area.
/// </summary>
public sealed record TaskQuery(TaskFilter Filter, DateOnly Today, IReadOnlyCollection<Guid> AreaIds);
