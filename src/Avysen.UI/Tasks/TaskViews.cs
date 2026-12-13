using Avysen.Core.Tasks;

namespace Avysen.UI.Tasks;

/// <summary>The filters behind the built-in task views.</summary>
public static class TaskViews
{
    /// <summary>Overdue, then due today.</summary>
    public static TaskFilter Today { get; } = new()
    {
        Statuses = TaskFilter.OpenStatuses,
        Due = [DueCondition.Overdue, DueCondition.Today],
        Group = TaskGrouping.DueBucket,
    };

    /// <summary>Everything due after today, grouped into the next seven days and later.</summary>
    public static TaskFilter Upcoming { get; } = new()
    {
        Statuses = TaskFilter.OpenStatuses,
        Due = [DueCondition.AfterToday],
        Group = TaskGrouping.DueBucket,
    };

    public static TaskFilter Overdue { get; } = new()
    {
        Statuses = TaskFilter.OpenStatuses,
        Due = [DueCondition.Overdue],
    };

    public static TaskFilter Waiting { get; } = new()
    {
        Statuses = [WorkTaskStatus.Waiting],
    };

    /// <summary>Every task, subtasks under their parents, grouped by status.</summary>
    public static TaskFilter All { get; } = new()
    {
        TopLevelOnly = true,
        Group = TaskGrouping.Status,
        Sort = new TaskSort(TaskSortField.Created),
    };

    /// <summary>The open tasks in one area, not those in the areas inside it, the soonest due first.</summary>
    public static TaskFilter OpenIn(Guid areaId) => new()
    {
        Statuses = TaskFilter.OpenStatuses,
        AreaIds = [areaId],
    };
}
