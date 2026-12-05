using Avysen.Core.Records;

namespace Avysen.Core.Tasks;

/// <summary>A single action. Called WorkTask so it never clashes with <see cref="System.Threading.Tasks.Task"/>.</summary>
public sealed class WorkTask : Record
{
    public const int TitleMaxLength = 500;

    public required string Title { get; set; }

    public string Notes { get; set; } = "";

    public WorkTaskStatus Status { get; set; }

    public Priority Priority { get; set; }

    /// <summary>The day it is due, a plain date with no zone, so "due Friday" stays Friday anywhere.</summary>
    public DateOnly? DueDate { get; set; }

    /// <summary>The instant it is due, in UTC, when it has a due time as well as a date.</summary>
    public DateTimeOffset? DueAt { get; set; }

    public Guid? AreaId { get; set; }

    /// <summary>The task this is a subtask of, or null for a top-level task. Subtasks are one level deep.</summary>
    public Guid? ParentId { get; set; }

    /// <summary>Where it sits in a manually ordered list. New tasks go last.</summary>
    public long Position { get; set; }

    /// <summary>When it was last marked done, or null while it is not done.</summary>
    public DateTimeOffset? CompletedAt { get; set; }

    public bool IsOpen => Status is not (WorkTaskStatus.Done or WorkTaskStatus.Cancelled);

    public bool IsSubtask => ParentId is not null;
}

/// <summary>Stored as these numbers; never renumber them.</summary>
public enum WorkTaskStatus
{
    ToDo = 0,
    InProgress = 1,
    Waiting = 2,
    Done = 3,
    Cancelled = 4,
}

/// <summary>Stored as these numbers, which sort from no priority up to high; never renumber them.</summary>
public enum Priority
{
    None = 0,
    Low = 1,
    Medium = 2,
    High = 3,
}

public static class TaskLabels
{
    public static string Of(WorkTaskStatus status) => status switch
    {
        WorkTaskStatus.ToDo => "To do",
        WorkTaskStatus.InProgress => "In progress",
        WorkTaskStatus.Waiting => "Waiting",
        WorkTaskStatus.Done => "Done",
        WorkTaskStatus.Cancelled => "Cancelled",
        _ => status.ToString(),
    };

    public static string Of(Priority priority) => priority switch
    {
        Priority.None => "None",
        Priority.Low => "Low",
        Priority.Medium => "Medium",
        Priority.High => "High",
        _ => priority.ToString(),
    };
}
