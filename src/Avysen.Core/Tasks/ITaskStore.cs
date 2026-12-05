namespace Avysen.Core.Tasks;

/// <summary>Stores tasks and their activity log (decision 0014).</summary>
public interface ITaskStore
{
    /// <summary>A live task, or null if it doesn't exist or is archived or deleted.</summary>
    Task<WorkTask?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Every live top-level task, or those in one area, oldest first. Subtasks are listed with their parent.</summary>
    Task<IReadOnlyList<WorkTask>> ListAsync(Guid? areaId = null, CancellationToken cancellationToken = default);

    /// <summary>The tasks a resolved filter matches, in its sort order.</summary>
    Task<IReadOnlyList<WorkTask>> QueryAsync(TaskQuery query, CancellationToken cancellationToken = default);

    /// <summary>A task's live subtasks, oldest first, with those in the trash too if asked.</summary>
    Task<IReadOnlyList<WorkTask>> ListSubtasksAsync(Guid parentId, bool includingDeleted = false, CancellationToken cancellationToken = default);

    /// <summary>Adds a task and its first activity entries in one transaction.</summary>
    Task AddAsync(WorkTask task, IReadOnlyCollection<TaskActivity> activity, CancellationToken cancellationToken = default);

    /// <summary>Saves changed tasks and any new activity entries in one transaction.</summary>
    /// <exception cref="Records.RecordConflictException">One of the tasks was changed since it was read; nothing was saved.</exception>
    Task UpdateAsync(IReadOnlyCollection<WorkTask> tasks, IReadOnlyCollection<TaskActivity> activity, CancellationToken cancellationToken = default);

    /// <summary>A task's activity log, oldest first; entries saved together follow the order of their kinds.</summary>
    Task<IReadOnlyList<TaskActivity>> ListActivityAsync(Guid taskId, CancellationToken cancellationToken = default);
}
