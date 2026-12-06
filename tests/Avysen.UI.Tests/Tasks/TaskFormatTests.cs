using System.Globalization;
using Avysen.Core.Tasks;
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

    // Saturday 5 December 2026.
    [Test]
    [Arguments(null, null, null)]
    [Arguments("2026-12-05", null, "Today")]
    [Arguments("2026-12-05", "14:00", "14:00")]
    [Arguments("2026-12-06", "14:00", "Tomorrow")]
    [Arguments("2026-12-07", null, "Monday")]
    [Arguments("2026-12-11", null, "Friday")]
    [Arguments("2026-12-12", null, "12 Dec")]
    [Arguments("2026-12-04", null, "4 Dec")]
    [Arguments("2027-01-04", null, "4 Jan 2027")]
    public async Task The_margin_shows_when_a_task_is_due_in_as_few_words_as_it_can(string? date, string? at, string? expected)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero));
        time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/London"));
        var clock = new UserClock(time);
        DateOnly? due = date is null ? null : DateOnly.Parse(date, CultureInfo.InvariantCulture);
        var task = new WorkTask { Title = "Call the bank", DueDate = due, DueAt = at is null ? null : clock.ToInstant(due!.Value, TimeOnly.Parse(at, CultureInfo.InvariantCulture)) };

        await Assert.That(TaskFormat.DueInMargin(task, clock)).IsEqualTo(expected);
    }
}
