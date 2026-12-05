namespace Avysen.Core.Tasks;

/// <summary>The fields a person edits on a task. The due time is a wall-clock time in the user's zone.</summary>
public sealed record TaskDetails(
    string Title,
    string Notes,
    WorkTaskStatus Status,
    Priority Priority,
    DateOnly? DueDate,
    TimeOnly? DueTime,
    Guid? AreaId);
