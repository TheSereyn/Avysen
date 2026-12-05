namespace Avysen.Core.Tasks;

/// <summary>A heading and the tasks under it, for a grouped list.</summary>
public sealed record TaskGroup(string Name, IReadOnlyList<WorkTask> Tasks);

/// <summary>Splits sorted tasks into groups, keeping their order within each group.</summary>
public static class TaskGroups
{
    public static IReadOnlyList<TaskGroup> Group(IReadOnlyList<WorkTask> tasks, TaskGrouping grouping, DateOnly today) => grouping switch
    {
        TaskGrouping.Status => Build(tasks, task => (int)task.Status, task => TaskLabels.Of(task.Status)),
        // Highest priority first.
        TaskGrouping.Priority => Build(tasks, task => -(int)task.Priority, task => TaskLabels.Of(task.Priority)),
        TaskGrouping.DueBucket => Build(tasks, task => (int)BucketOf(task, today), task => BucketName(BucketOf(task, today))),
        _ => tasks.Count == 0 ? [] : [new TaskGroup("", tasks)],
    };

    public static DueBucket BucketOf(WorkTask task, DateOnly today) => task.DueDate switch
    {
        null => DueBucket.NoDate,
        { } date when date < today => DueBucket.Overdue,
        { } date when date == today => DueBucket.Today,
        { } date when date <= today.AddDays(7) => DueBucket.Next7Days,
        _ => DueBucket.Later,
    };

    public static string BucketName(DueBucket bucket) => bucket switch
    {
        DueBucket.Overdue => "Overdue",
        DueBucket.Today => "Today",
        DueBucket.Next7Days => "Next 7 days",
        DueBucket.Later => "Later",
        _ => "No date",
    };

    private static IReadOnlyList<TaskGroup> Build(IReadOnlyList<WorkTask> tasks, Func<WorkTask, int> order, Func<WorkTask, string> name) =>
        tasks.GroupBy(order)
            .OrderBy(group => group.Key)
            .Select(group => new TaskGroup(name(group.First()), group.ToList()))
            .ToList();
}

/// <summary>Due date buckets, in the order they are shown.</summary>
public enum DueBucket
{
    Overdue,
    Today,
    Next7Days,
    Later,
    NoDate,
}
