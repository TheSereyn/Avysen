using Avysen.UI.Home;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.UI.Tests.Home;

public class HomeTests
{
    private static readonly AppInfo _testAppInfo = new("1.2.3", ".NET 10.0.0");

    [Test]
    public async Task Shows_today_in_the_local_time_zone()
    {
        // 00:30 UTC on 29 March is still 28 March in New York.
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 3, 29, 0, 30, 0, TimeSpan.Zero));
        time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("America/New_York"));
        using var context = CreateContext(time);

        var home = context.Render<Avysen.UI.Home.Home>();

        var expected = new DateTimeOffset(2026, 3, 28, 20, 30, 0, TimeSpan.FromHours(-4)).ToString("D");
        await Assert.That(home.Find(".today").TextContent).IsEqualTo(expected);
    }

    [Test]
    public async Task About_is_hidden_until_toggled()
    {
        using var context = CreateContext(new FakeTimeProvider());
        var home = context.Render<Avysen.UI.Home.Home>();

        await Assert.That(home.FindAll(".about")).IsEmpty();
        await Assert.That(home.Find(".about-toggle").GetAttribute("aria-expanded")).IsEqualTo("false");

        home.Find(".about-toggle").Click();

        await Assert.That(home.Find(".about-toggle").GetAttribute("aria-expanded")).IsEqualTo("true");
        await Assert.That(home.Find(".about").TextContent).Contains("1.2.3");
        await Assert.That(home.Find(".about").TextContent).Contains(".NET 10.0.0");

        home.Find(".about-toggle").Click();

        await Assert.That(home.FindAll(".about")).IsEmpty();
    }

    [Test]
    public async Task Has_a_page_heading()
    {
        using var context = CreateContext(new FakeTimeProvider());

        var home = context.Render<Avysen.UI.Home.Home>();

        await Assert.That(home.Find("h1").TextContent).IsEqualTo("Avysen");
    }

    private static BunitContext CreateContext(TimeProvider time)
    {
        var context = new BunitContext();
        context.Services.AddSingleton(time);
        context.Services.AddSingleton(_testAppInfo);
        return context;
    }
}
