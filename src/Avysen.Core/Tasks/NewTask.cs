namespace Avysen.Core.Tasks;

/// <summary>A task that passed the rules but isn't saved yet, with the activity entries to save with it.</summary>
public sealed record NewTask(WorkTask Task, IReadOnlyList<TaskActivity> Activity);
