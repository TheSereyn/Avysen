using Avysen.UI.Tests.Fixtures;
using Bunit;

namespace Avysen.UI.Tests;

public class BunitUnderTUnitTests
{
    [Test]
    public async Task Renders_a_component_with_its_parameters()
    {
        using var context = new BunitContext();

        var counter = context.Render<Counter>(parameters => parameters.Add(c => c.Label, "Clicks"));

        await Assert.That(counter.Find(".label").TextContent).IsEqualTo("Clicks: 0");
    }

    [Test]
    public async Task Rerenders_after_a_click()
    {
        using var context = new BunitContext();
        var counter = context.Render<Counter>(parameters => parameters.Add(c => c.Label, "Clicks"));

        counter.Find("button").Click();
        counter.Find("button").Click();

        await Assert.That(counter.Find(".count").TextContent).IsEqualTo("2");
    }
}
