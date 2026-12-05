using Avysen.Core.Records;

namespace Avysen.Core.Tasks;

/// <summary>
/// One entry in a task's activity log: when it was created, and each change of status, due date or
/// area. Values are stored as invariant text: the status name, an ISO date with an optional UTC
/// instant, or an area ID.
/// </summary>
public sealed class TaskActivity : Record
{
    public Guid TaskId { get; set; }

    public TaskActivityKind Kind { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }
}

/// <summary>Stored as these numbers; never renumber them.</summary>
public enum TaskActivityKind
{
    Created = 0,
    StatusChanged = 1,
    DueChanged = 2,
    Moved = 3,
}
