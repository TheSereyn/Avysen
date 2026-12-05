namespace Avysen.Core.Tasks;

/// <summary>What a quick action changed, so <see cref="TaskService.UndoAsync"/> can put it back.</summary>
public sealed record TaskUndo(IReadOnlyList<TaskUndo.Previous> Tasks)
{
    public static TaskUndo Of(IEnumerable<WorkTask> tasks) =>
        new(tasks.Select(task => new Previous(task.Id, task.Status, task.DueDate, task.DueAt)).ToList());

    /// <summary>A task's status and due date before the action.</summary>
    public sealed record Previous(Guid Id, WorkTaskStatus Status, DateOnly? DueDate, DateTimeOffset? DueAt);
}
