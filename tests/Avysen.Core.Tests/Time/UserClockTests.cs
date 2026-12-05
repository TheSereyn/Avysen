using Avysen.Core.Time;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.Core.Tests.Time;

public class UserClockTests
{
    private static (UserClock Clock, FakeTimeProvider Time) ClockAt(string utc, string zoneId)
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse(utc));
        time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById(zoneId));
        return (new UserClock(time), time);
    }

    [Test]
    public async Task The_zone_comes_from_the_time_provider()
    {
        var (clock, _) = ClockAt("2026-06-01T12:00:00Z", "Europe/London");

        await Assert.That(clock.ZoneId).IsEqualTo("Europe/London");
    }

    [Test]
    // 23:59:59 in each zone, one second before local midnight.
    [Arguments("Europe/London", "2026-06-30T22:59:59Z")]
    [Arguments("America/New_York", "2026-07-01T03:59:59Z")]
    [Arguments("Australia/Sydney", "2026-06-30T13:59:59Z")]
    public async Task Today_changes_at_local_midnight(string zoneId, string utc)
    {
        var (clock, time) = ClockAt(utc, zoneId);

        await Assert.That(clock.Today).IsEqualTo(new DateOnly(2026, 6, 30));

        time.Advance(TimeSpan.FromSeconds(1));

        await Assert.That(clock.Today).IsEqualTo(new DateOnly(2026, 7, 1));
    }

    [Test]
    public async Task Today_is_the_users_date_not_the_utc_date()
    {
        // 23:30 UTC on 30 June is already 1 July in Sydney and still 30 June in New York.
        var (sydney, _) = ClockAt("2026-06-30T23:30:00Z", "Australia/Sydney");
        var (newYork, _) = ClockAt("2026-06-30T23:30:00Z", "America/New_York");

        await Assert.That(sydney.Today).IsEqualTo(new DateOnly(2026, 7, 1));
        await Assert.That(newYork.Today).IsEqualTo(new DateOnly(2026, 6, 30));
    }

    [Test]
    public async Task Today_changes_when_midnight_is_skipped()
    {
        // In Santiago the clocks go from 23:59:59 on 5 September 2026 straight to 01:00 on the 6th.
        var (clock, time) = ClockAt("2026-09-06T03:59:59Z", "America/Santiago");

        await Assert.That(clock.Today).IsEqualTo(new DateOnly(2026, 9, 5));

        time.Advance(TimeSpan.FromSeconds(1));

        await Assert.That(clock.Today).IsEqualTo(new DateOnly(2026, 9, 6));
        await Assert.That(clock.Now.Hour).IsEqualTo(1);
    }

    [Test]
    // London: the day the clocks go forward (23 hours) and the day they go back (25 hours).
    [Arguments("Europe/London", "2026-03-28T23:59:59Z", "2026-03-29", "2026-03-29T23:00:00Z")]
    [Arguments("Europe/London", "2026-10-24T22:59:59Z", "2026-10-25", "2026-10-26T00:00:00Z")]
    // New York: the same two days.
    [Arguments("America/New_York", "2026-03-08T04:59:59Z", "2026-03-08", "2026-03-09T04:00:00Z")]
    [Arguments("America/New_York", "2026-11-01T03:59:59Z", "2026-11-01", "2026-11-02T05:00:00Z")]
    public async Task Today_lasts_the_whole_local_day_across_daylight_saving_changes(string zoneId, string lastSecondBefore, string day, string firstInstantAfter)
    {
        var (clock, time) = ClockAt(lastSecondBefore, zoneId);
        var expectedDay = DateOnly.Parse(day);

        await Assert.That(clock.Today).IsEqualTo(expectedDay.AddDays(-1));

        time.Advance(TimeSpan.FromSeconds(1));
        await Assert.That(clock.Today).IsEqualTo(expectedDay);

        time.SetUtcNow(DateTimeOffset.Parse(firstInstantAfter).AddSeconds(-1));
        await Assert.That(clock.Today).IsEqualTo(expectedDay);

        time.Advance(TimeSpan.FromSeconds(1));
        await Assert.That(clock.Today).IsEqualTo(expectedDay.AddDays(1));
    }

    [Test]
    public async Task This_week_runs_monday_to_sunday()
    {
        // Wednesday 1 July 2026 in London.
        var (clock, _) = ClockAt("2026-07-01T12:00:00Z", "Europe/London");

        await Assert.That(clock.ThisWeek).IsEqualTo(new DateRange(new DateOnly(2026, 6, 29), new DateOnly(2026, 7, 5)));
    }

    [Test]
    public async Task This_week_changes_at_local_midnight_on_sunday()
    {
        // 23:59:59 on Sunday 5 July 2026 in New York.
        var (clock, time) = ClockAt("2026-07-06T03:59:59Z", "America/New_York");

        await Assert.That(clock.ThisWeek.Start).IsEqualTo(new DateOnly(2026, 6, 29));

        time.Advance(TimeSpan.FromSeconds(1));

        await Assert.That(clock.ThisWeek.Start).IsEqualTo(new DateOnly(2026, 7, 6));
    }

    [Test]
    // 1 January 2027 is a Friday, so it belongs to ISO week 53 of 2026.
    [Arguments("2027-01-01", "2026-12-28", "2027-01-03")]
    // 31 December 2024 is a Tuesday in ISO week 1 of 2025.
    [Arguments("2024-12-31", "2024-12-30", "2025-01-05")]
    public async Task Iso_weeks_cross_the_year_end(string date, string monday, string sunday)
    {
        var week = UserClock.IsoWeekOf(DateOnly.Parse(date));

        await Assert.That(week).IsEqualTo(new DateRange(DateOnly.Parse(monday), DateOnly.Parse(sunday)));
    }

    [Test]
    public async Task A_task_is_overdue_from_local_midnight_after_its_due_date()
    {
        // 23:59:59 on 30 June 2026 in Sydney.
        var (clock, time) = ClockAt("2026-06-30T13:59:59Z", "Australia/Sydney");
        var due = new DateOnly(2026, 6, 30);

        await Assert.That(clock.IsOverdue(due)).IsFalse();

        time.Advance(TimeSpan.FromSeconds(1));

        await Assert.That(clock.IsOverdue(due)).IsTrue();
        await Assert.That(clock.IsOverdue(due.AddDays(1))).IsFalse();
    }

    [Test]
    public async Task A_due_time_in_the_users_zone_is_stored_as_a_utc_instant()
    {
        var (clock, _) = ClockAt("2026-06-01T12:00:00Z", "Europe/London");

        var instant = clock.ToInstant(new DateOnly(2026, 7, 1), new TimeOnly(13, 0));

        await Assert.That(instant).IsEqualTo(DateTimeOffset.Parse("2026-07-01T12:00:00Z"));
        await Assert.That(instant.Offset).IsEqualTo(TimeSpan.Zero);
    }

    [Test]
    public async Task A_date_range_cannot_end_before_it_starts()
    {
        await Assert.That(() => new DateRange(new DateOnly(2026, 7, 2), new DateOnly(2026, 7, 1)))
            .Throws<ArgumentException>();
    }

    [Test]
    [Arguments("Europe/London", "2026-07-01T12:00:00Z", "2026-07-01T23:00:00Z")]
    [Arguments("America/New_York", "2026-07-01T12:00:00Z", "2026-07-02T04:00:00Z")]
    // The night the clocks go forward in London, the next day starts at the usual midnight.
    [Arguments("Europe/London", "2026-03-28T12:00:00Z", "2026-03-29T00:00:00Z")]
    // In Santiago midnight is skipped on 6 September 2026, so the day starts at 01:00.
    [Arguments("America/Santiago", "2026-09-05T12:00:00Z", "2026-09-06T04:00:00Z")]
    public async Task Next_midnight_is_when_the_next_local_day_starts(string zoneId, string now, string expected)
    {
        var (clock, time) = ClockAt(now, zoneId);

        await Assert.That(clock.NextMidnight).IsEqualTo(DateTimeOffset.Parse(expected));

        time.SetUtcNow(clock.NextMidnight);
        await Assert.That(clock.Today).IsEqualTo(DateOnly.FromDateTime(DateTimeOffset.Parse(now).UtcDateTime).AddDays(1));
    }
}
