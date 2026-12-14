using Avysen.Core.Tasks;

namespace Avysen.Core.Pages;

/// <summary>
/// The settings of a task list embedded in a page, as its <c>taskQuery</c> node stores them: plain words, so the
/// document stays readable and the host can check every value. They become an ordinary <see cref="TaskFilter"/>.
/// </summary>
public sealed record TaskListEmbed
{
    /// <summary>The page's Area, which is the one it is opened from, or all of its Areas from Pages (see <see cref="AreaContext"/>).</summary>
    public const string ThisArea = "this";

    public const string AnyArea = "any";

    /// <summary><see cref="ThisArea"/>, <see cref="AnyArea"/>, or an Area's ID.</summary>
    public string Area { get; init; } = ThisArea;

    public bool SubAreas { get; init; } = true;

    public TaskListStatus Status { get; init; } = TaskListStatus.Open;

    public TaskListDue Due { get; init; } = TaskListDue.Any;

    /// <summary>The one priority to show, or null for any.</summary>
    public Priority? Priority { get; init; }

    /// <summary>The words each setting is stored as, in the order a menu lists them.</summary>
    public static IReadOnlyList<string> StatusWords { get; } = ["open", "waiting", "done", "all"];

    public static IReadOnlyList<string> DueWords { get; } = ["any", "overdue", "today", "next7Days", "noDate"];

    public static IReadOnlyList<string> PriorityWords { get; } = ["any", "high", "medium", "low", "none"];

    /// <summary>Reads the settings from a node's attributes, as the island passes them. A word it doesn't know reads as the default.</summary>
    public static TaskListEmbed From(string? area, bool? subAreas, string? status, string? due, string? priority) => new()
    {
        Area = area is AnyArea || (area is not null && Guid.TryParseExact(area, "D", out _)) ? area : ThisArea,
        SubAreas = subAreas ?? true,
        Status = StatusWords.ToList().IndexOf(status ?? "") is var s and >= 0 ? (TaskListStatus)s : TaskListStatus.Open,
        Due = DueWords.ToList().IndexOf(due ?? "") is var d and >= 0 ? (TaskListDue)d : TaskListDue.Any,
        Priority = priority switch
        {
            "high" => Tasks.Priority.High,
            "medium" => Tasks.Priority.Medium,
            "low" => Tasks.Priority.Low,
            "none" => Tasks.Priority.None,
            _ => null,
        },
    };

    public string StatusWord => StatusWords[(int)Status];

    public string DueWord => DueWords[(int)Due];

    public string PriorityWord => Priority switch
    {
        Tasks.Priority.High => "high",
        Tasks.Priority.Medium => "medium",
        Tasks.Priority.Low => "low",
        Tasks.Priority.None => "none",
        _ => "any",
    };

    /// <summary>
    /// The Areas these settings list, given the page's (see <see cref="AreaContext"/>): the page's for "this area",
    /// the one chosen for an Area's ID, and none, which is any Area, for "any".
    /// </summary>
    public IReadOnlyList<Guid> AreasFor(IReadOnlyList<Guid> pageAreaIds) => Area switch
    {
        AnyArea => [],
        ThisArea => pageAreaIds,
        _ => [Guid.Parse(Area)],
    };

    /// <summary>Whether these settings ask for the page's Area when the page has none, so there's nothing to list.</summary>
    public bool NeedsPageArea(IReadOnlyList<Guid> pageAreaIds) => Area == ThisArea && pageAreaIds.Count == 0;

    /// <summary>
    /// What the list shows, in words: "Open tasks in Home and its sub-areas, due today, high priority", or "in Home and
    /// Work and their sub-areas" when the page's context is two Areas.
    /// </summary>
    /// <param name="pageAreaIds">The Areas of the page the list is on.</param>
    /// <param name="areaName">An Area's name by its ID, or null if it's gone.</param>
    public string Describe(IReadOnlyList<Guid> pageAreaIds, Func<Guid, string?> areaName)
    {
        var what = Status switch
        {
            TaskListStatus.Waiting => "Waiting tasks",
            TaskListStatus.Done => "Done tasks",
            TaskListStatus.All => "Tasks",
            _ => "Open tasks",
        };
        if (AreasFor(pageAreaIds) is { Count: > 0 } listed)
        {
            var names = listed.Select(id => areaName(id) ?? "an area that's gone").ToList();
            var name = names.Count == 1 ? names[0] : $"{string.Join(", ", names[..^1])} and {names[^1]}";
            what += SubAreas ? $" in {name} and {(names.Count == 1 ? "its" : "their")} sub-areas" : $" in {name}";
        }
        else if (Area == AnyArea)
        {
            what += " in any area";
        }

        var due = Due switch
        {
            TaskListDue.Overdue => "overdue",
            TaskListDue.Today => "due today",
            TaskListDue.Next7Days => "due in the next 7 days",
            TaskListDue.NoDate => "with no date",
            _ => "",
        };
        var priority = Priority switch
        {
            null => "",
            Tasks.Priority.None => "no priority",
            { } chosen => $"{TaskLabels.Of(chosen).ToLowerInvariant()} priority",
        };
        return string.Join(", ", new[] { what, due, priority }.Where(part => part != ""));
    }

    /// <summary>The task filter these settings mean on a page whose context is <paramref name="pageAreaIds"/>.</summary>
    public TaskFilter ToFilter(IReadOnlyList<Guid> pageAreaIds) => new()
    {
        AreaIds = [.. AreasFor(pageAreaIds)],
        IncludeSubAreas = SubAreas,
        Statuses = Status switch
        {
            TaskListStatus.Open => TaskFilter.OpenStatuses,
            TaskListStatus.Waiting => [WorkTaskStatus.Waiting],
            TaskListStatus.Done => [WorkTaskStatus.Done],
            _ => [],
        },
        Due = Due switch
        {
            TaskListDue.Overdue => [DueCondition.Overdue],
            TaskListDue.Today => [DueCondition.Today],
            TaskListDue.Next7Days => [DueCondition.Next7Days],
            TaskListDue.NoDate => [DueCondition.NoDate],
            _ => [],
        },
        Priorities = Priority is { } priority ? [priority] : [],
        Sort = new TaskSort(TaskSortField.DueDate),
    };
}

/// <summary>Which tasks a task list embed shows by status. Stored by <see cref="TaskListEmbed.StatusWords"/>.</summary>
public enum TaskListStatus
{
    Open,
    Waiting,
    Done,
    All,
}

/// <summary>Which tasks a task list embed shows by due date. Stored by <see cref="TaskListEmbed.DueWords"/>.</summary>
public enum TaskListDue
{
    Any,
    Overdue,
    Today,
    Next7Days,
    NoDate,
}
