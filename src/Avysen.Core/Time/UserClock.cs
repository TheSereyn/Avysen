using System.Globalization;

namespace Avysen.Core.Time;

/// <summary>
/// The current time and calendar boundaries in the user's time zone. The time and the zone both
/// come from the injected <see cref="TimeProvider"/>: the system clock and the system's zone in
/// the app, a <c>FakeTimeProvider</c> in tests.
/// </summary>
public sealed class UserClock(TimeProvider timeProvider)
{
    /// <summary>The user's time zone, as the system reports it.</summary>
    public TimeZoneInfo Zone => timeProvider.LocalTimeZone;

    /// <summary>The IANA ID of the user's zone, such as <c>Europe/London</c>, for storing with timed events.</summary>
    public string ZoneId => IanaId(Zone);

    /// <summary>The current instant in UTC.</summary>
    public DateTimeOffset UtcNow => timeProvider.GetUtcNow();

    /// <summary>The current wall-clock time in the user's zone.</summary>
    public DateTimeOffset Now => TimeZoneRules.ToLocal(UtcNow, Zone);

    /// <summary>Today's date in the user's zone.</summary>
    public DateOnly Today => DateOnly.FromDateTime(Now.DateTime);

    /// <summary>
    /// The instant the next day starts in the user's zone. Where the clocks skip midnight, that is
    /// the first moment of the new day, such as 01:00.
    /// </summary>
    public DateTimeOffset NextMidnight => TimeZoneRules.ToInstant(Today.AddDays(1), TimeOnly.MinValue, Zone);

    /// <summary>The ISO week containing today, Monday to Sunday, in the user's zone.</summary>
    public DateRange ThisWeek => IsoWeekOf(Today);

    /// <summary>Whether a task due on <paramref name="dueDate"/> is overdue: its date is before today in the user's zone.</summary>
    public bool IsOverdue(DateOnly dueDate) => dueDate < Today;

    /// <summary>The instant at which <paramref name="date"/> and <paramref name="time"/> occur in the user's zone.</summary>
    public DateTimeOffset ToInstant(DateOnly date, TimeOnly time) => TimeZoneRules.ToInstant(date, time, Zone);

    /// <summary>The ISO week, Monday to Sunday, that contains <paramref name="date"/>.</summary>
    public static DateRange IsoWeekOf(DateOnly date)
    {
        var day = date.ToDateTime(TimeOnly.MinValue);
        var monday = DateOnly.FromDateTime(ISOWeek.ToDateTime(ISOWeek.GetYear(day), ISOWeek.GetWeekOfYear(day), DayOfWeek.Monday));
        return new DateRange(monday, monday.AddDays(6));
    }

    private static string IanaId(TimeZoneInfo zone)
    {
        if (zone.HasIanaId)
        {
            return zone.Id;
        }

        return TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var ianaId) ? ianaId : zone.Id;
    }
}
