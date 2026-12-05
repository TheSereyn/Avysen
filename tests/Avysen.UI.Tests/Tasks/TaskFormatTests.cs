using System.Globalization;
using Avysen.Core.Time;
using Avysen.UI.Tasks;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.UI.Tests.Tasks;

public class TaskFormatTests
{
    [Test]
    [Arguments("en-US", "8 Dec 2026, 1:30 PM")]
    [Arguments("en-GB", "8 Dec 2026, 13:30")]
    public async Task When_shows_the_date_and_the_cultures_short_time(string culture, string expected)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero));
        time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/London"));

        var text = TaskFormat.When(new DateTimeOffset(2026, 12, 8, 13, 30, 0, TimeSpan.Zero), new UserClock(time));

        await Assert.That(text.Replace(' ', ' ')).IsEqualTo(expected);
    }

    [Test]
    public async Task A_due_date_in_another_year_shows_the_year()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero));
        time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/London"));
        var clock = new UserClock(time);

        await Assert.That(TaskFormat.Due(new DateOnly(2026, 12, 8), null, clock)).IsEqualTo("Tue 8 Dec");
        await Assert.That(TaskFormat.Due(new DateOnly(2027, 1, 4), null, clock)).IsEqualTo("Mon 4 Jan 2027");
    }
}
