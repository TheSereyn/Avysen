namespace Avysen.Core.Time;

/// <summary>
/// The one place that applies daylight saving rules (docs/decisions/0005-time-storage.md).
/// A local time in a skipped hour moves forward by the length of the gap; an ambiguous local
/// time takes the earlier offset, so it means the first of the two instants.
/// </summary>
public static class TimeZoneRules
{
    /// <summary>The instant at which <paramref name="date"/> and <paramref name="time"/> occur in <paramref name="zone"/>.</summary>
    public static DateTimeOffset ToInstant(DateOnly date, TimeOnly time, TimeZoneInfo zone) =>
        ToInstant(date.ToDateTime(time), zone);

    /// <summary>The instant at which the wall-clock time <paramref name="local"/> occurs in <paramref name="zone"/>.</summary>
    public static DateTimeOffset ToInstant(DateTime local, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);

        if (zone.IsAmbiguousTime(local))
        {
            // The larger offset is the one in force before the clocks went back.
            var offset = zone.GetAmbiguousTimeOffsets(local).Max();
            return new DateTimeOffset(local, offset).ToUniversalTime();
        }

        if (zone.IsInvalidTime(local))
        {
            // Read the time with the offset in force before the gap. That instant falls just
            // after the transition, where the wall clock shows the time moved forward by the gap.
            return new DateTimeOffset(local, OffsetBeforeGap(local, zone)).ToUniversalTime();
        }

        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>The wall-clock time in <paramref name="zone"/> at <paramref name="instant"/>.</summary>
    public static DateTimeOffset ToLocal(DateTimeOffset instant, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return TimeZoneInfo.ConvertTime(instant, zone);
    }

    private static TimeSpan OffsetBeforeGap(DateTime local, TimeZoneInfo zone)
    {
        // A day before the skipped time is safely before the transition: no zone changes its
        // offset twice in one day.
        var instantBefore = DateTime.SpecifyKind(local, DateTimeKind.Utc) - zone.BaseUtcOffset - TimeSpan.FromDays(1);
        return zone.GetUtcOffset(instantBefore);
    }
}
