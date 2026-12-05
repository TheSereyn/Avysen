namespace Avysen.Core.Tasks;

/// <summary>
/// A task can't be completed while it has open subtasks unless the user confirms completing them
/// all. The UI asks, then completes them with the task or leaves the task open.
/// </summary>
public sealed class OpenSubtasksException(int openSubtasks)
    : Exception($"This task has {openSubtasks} open subtask{(openSubtasks == 1 ? "" : "s")}.")
{
    public int OpenSubtasks { get; } = openSubtasks;
}
