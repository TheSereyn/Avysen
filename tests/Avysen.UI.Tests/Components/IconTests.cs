using Avysen.UI.Components;
using Bunit;

namespace Avysen.UI.Tests.Components;

public class IconTests
{
    [Test]
    public async Task Every_icon_has_a_shape()
    {
        using var context = new BunitContext();

        foreach (var name in Enum.GetValues<IconName>())
        {
            var icon = context.Render<Icon>(parameters => parameters.Add(p => p.Name, name));

            await Assert.That(icon.Find("svg").Children.Length).IsGreaterThan(0).Because(name.ToString());
        }
    }

    [Test]
    public async Task Is_hidden_from_assistive_technology_without_a_label()
    {
        using var context = new BunitContext();

        var svg = context.Render<Icon>(parameters => parameters.Add(p => p.Name, IconName.Plus)).Find("svg");

        await Assert.That(svg.GetAttribute("aria-hidden")).IsEqualTo("true");
        await Assert.That(svg.HasAttribute("role")).IsFalse();
    }

    [Test]
    public async Task Is_an_image_named_by_its_label()
    {
        using var context = new BunitContext();

        var svg = context.Render<Icon>(parameters => parameters.Add(p => p.Name, IconName.Flag).Add(p => p.Label, "High priority")).Find("svg");

        await Assert.That(svg.GetAttribute("role")).IsEqualTo("img");
        await Assert.That(svg.GetAttribute("aria-label")).IsEqualTo("High priority");
        await Assert.That(svg.HasAttribute("aria-hidden")).IsFalse();
    }
}
