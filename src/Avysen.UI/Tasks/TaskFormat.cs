using System.Globalization;
using Avysen.Core.Areas;
using Avysen.Core.Tasks;
using Avysen.Core.Time;

namespace Avysen.UI.Tasks;

/// <summary>How task values read on screen, in the user's zone and culture.</summary>
public static class TaskFormat
{
    /// <summary>"Fri 3 Jul", with the year if it isn't this year, and the time if there is one.</summary>
    public static string Due(DateOnly date, DateTimeOffset? at, UserClock clock)
    {
        var text = date.ToString(date.Year == clock.Today.Year ? "ddd d MMM" : "ddd d MMM yyyy", CultureInfo.CurrentCulture);
        return at is { } instant
            ? $"{text} {TimeZoneRules.ToLocal(instant, clock.Zone).ToString("t", CultureInfo.CurrentCulture)}"
            : text;
    }

    public static string? Due(WorkTask task, UserClock clock) =>
        task.DueDate is { } date ? Due(date, task.DueAt, clock) : null;

    /// <summary>
    /// When a task is due, short enough for the margin: the time if that's today, or "Today", "Tomorrow",
    /// a weekday within the next week, or "4 Dec", with the year if it isn't this year.
    /// </summary>
    public static string? DueInMargin(WorkTask task, UserClock clock)
    {
        if (task.DueDate is not { } date)
        {
            return null;
        }

        var today = clock.Today;
        return (date.DayNumber - today.DayNumber) switch
        {
            0 when task.DueAt is { } at => TimeZoneRules.ToLocal(at, clock.Zone).ToString("t", CultureInfo.CurrentCulture),
            0 => "Today",
            1 => "Tomorrow",
            // A week from today has today's weekday, so it has its date instead.
            > 1 and < 7 => date.ToString("dddd", CultureInfo.CurrentCulture),
            _ => date.ToString(date.Year == today.Year ? "d MMM" : "d MMM yyyy", CultureInfo.CurrentCulture),
        };
    }

    /// <summary>"5 Dec 2026, 13:30" in the user's zone and the culture's time format.</summary>
    public static string When(DateTimeOffset instant, UserClock clock)
    {
        var local = TimeZoneRules.ToLocal(instant, clock.Zone);
        // "t" alone is the short time pattern; inside a custom pattern it would mean the AM/PM letter.
        return $"{local.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}, {local.ToString("t", CultureInfo.CurrentCulture)}";
    }

    /// <summary>What an activity entry says, such as "Status: To do → Done".</summary>
    public static string Activity(TaskActivity entry, IReadOnlyCollection<Area> areas, UserClock clock) => entry.Kind switch
    {
        TaskActivityKind.Created => "Created",
        TaskActivityKind.StatusChanged => $"Status: {StatusText(entry.OldValue)} → {StatusText(entry.NewValue)}",
        TaskActivityKind.DueChanged => $"Due: {DueText(entry.OldValue, clock)} → {DueText(entry.NewValue, clock)}",
        TaskActivityKind.Moved => $"Area: {AreaText(entry.OldValue, areas)} → {AreaText(entry.NewValue, areas)}",
        _ => entry.Kind.ToString(),
    };

    private static string StatusText(string? value) =>
        Enum.TryParse<WorkTaskStatus>(value, out var status) ? TaskLabels.Of(status) : value ?? "none";

    private static string DueText(string? value, UserClock clock) =>
        TaskService.DecodeDue(value) is ({ } date, var at) ? Due(date, at, clock) : "none";

    private static string AreaText(string? value, IReadOnlyCollection<Area> areas) =>
        value is null ? "none"
        : Guid.TryParse(value, out var id) && areas.FirstOrDefault(area => area.Id == id) is { } area ? area.Name
        : "an archived or deleted area";
}
