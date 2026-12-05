using Avysen.Core.Time;

namespace Avysen.Core.Tests.Time;

public class TimeZoneRulesTests
{
    [Test]
    // London: 01:00 GMT jumps to 02:00 BST on 29 March 2026.
    [Arguments("Europe/London", "2026-03-29T01:30:00", "2026-03-29T01:30:00Z", "2026-03-29T02:30:00")]
    // New York: 02:00 EST jumps to 03:00 EDT on 8 March 2026.
    [Arguments("America/New_York", "2026-03-08T02:30:00", "2026-03-08T07:30:00Z", "2026-03-08T03:30:00")]
    // Sydney: 02:00 AEST jumps to 03:00 AEDT on 4 October 2026.
    [Arguments("Australia/Sydney", "2026-10-04T02:15:00", "2026-10-03T16:15:00Z", "2026-10-04T03:15:00")]
    // Santiago: midnight jumps to 01:00 on 6 September 2026, so the day starts at 01:00.
    [Arguments("America/Santiago", "2026-09-06T00:00:00", "2026-09-06T04:00:00Z", "2026-09-06T01:00:00")]
    public async Task A_local_time_in_a_skipped_hour_moves_forward(string zoneId, string local, string expectedUtc, string expectedLocal)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);

        var instant = TimeZoneRules.ToInstant(DateTime.Parse(local), zone);

        await Assert.That(instant).IsEqualTo(DateTimeOffset.Parse(expectedUtc));
        await Assert.That(TimeZoneRules.ToLocal(instant, zone).DateTime).IsEqualTo(DateTime.Parse(expectedLocal));
    }

    [Test]
    // London: 01:30 happens twice on 25 October 2026, first in BST (+01:00).
    [Arguments("Europe/London", "2026-10-25T01:30:00", "2026-10-25T00:30:00Z")]
    // New York: 01:30 happens twice on 1 November 2026, first in EDT (-04:00).
    [Arguments("America/New_York", "2026-11-01T01:30:00", "2026-11-01T05:30:00Z")]
    // Sydney: 02:30 happens twice on 5 April 2026, first in AEDT (+11:00).
    [Arguments("Australia/Sydney", "2026-04-05T02:30:00", "2026-04-04T15:30:00Z")]
    public async Task An_ambiguous_local_time_takes_the_earlier_offset(string zoneId, string local, string expectedUtc)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);

        var instant = TimeZoneRules.ToInstant(DateTime.Parse(local), zone);

        await Assert.That(instant).IsEqualTo(DateTimeOffset.Parse(expectedUtc));
    }

    [Test]
    [Arguments("Europe/London", "2026-07-01T13:00:00", "2026-07-01T12:00:00Z")]
    [Arguments("Europe/London", "2026-12-01T13:00:00", "2026-12-01T13:00:00Z")]
    [Arguments("America/New_York", "2026-07-01T13:00:00", "2026-07-01T17:00:00Z")]
    public async Task An_ordinary_local_time_converts_with_its_offset(string zoneId, string local, string expectedUtc)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);

        var instant = TimeZoneRules.ToInstant(DateTime.Parse(local), zone);

        await Assert.That(instant).IsEqualTo(DateTimeOffset.Parse(expectedUtc));
        await Assert.That(instant.Offset).IsEqualTo(TimeSpan.Zero);
    }

    [Test]
    public async Task A_date_and_time_convert_like_the_same_wall_clock_time()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

        var instant = TimeZoneRules.ToInstant(new DateOnly(2026, 3, 29), new TimeOnly(1, 30), zone);

        await Assert.That(instant).IsEqualTo(DateTimeOffset.Parse("2026-03-29T01:30:00Z"));
    }
}
