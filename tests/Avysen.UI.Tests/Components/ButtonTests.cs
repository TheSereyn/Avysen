using Avysen.UI.Components;
using Bunit;

namespace Avysen.UI.Tests.Components;

public class ButtonTests
{
    [Test]
    public async Task Does_not_submit_a_form_unless_told_to()
    {
        using var context = new BunitContext();

        await Assert.That(context.Render<Button>().Find("button").GetAttribute("type")).IsEqualTo("button");
        await Assert.That(context.Render<Button>(parameters => parameters.Add(p => p.Type, "submit")).Find("button").GetAttribute("type")).IsEqualTo("submit");
    }

    [Test]
    [Arguments(ButtonVariant.Standard, false, "button standard")]
    [Arguments(ButtonVariant.Primary, false, "button primary")]
    [Arguments(ButtonVariant.Quiet, true, "button quiet small")]
    [Arguments(ButtonVariant.Danger, true, "button danger small")]
    public async Task Looks_like_its_variant_and_size(ButtonVariant variant, bool small, string expected)
    {
        using var context = new BunitContext();

        var button = context.Render<Button>(parameters => parameters.Add(p => p.Variant, variant).Add(p => p.Small, small)).Find("button");

        await Assert.That(button.ClassName).IsEqualTo(expected);
    }

    [Test]
    public async Task Passes_on_clicks_and_other_attributes_and_keeps_its_own_classes()
    {
        using var context = new BunitContext();
        var clicks = 0;

        var button = context.Render<Button>(parameters => parameters
            .AddUnmatched("id", "save")
            .AddUnmatched("disabled", true)
            .AddUnmatched("class", "wide")
            .AddUnmatched("onclick", Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => clicks++))
            .AddChildContent("Save")).Find("button");
        button.Click();

        await Assert.That(clicks).IsEqualTo(1);
        await Assert.That(button.Id).IsEqualTo("save");
        await Assert.That(button.HasAttribute("disabled")).IsTrue();
        await Assert.That(button.ClassName).IsEqualTo("button standard wide");
        await Assert.That(button.TextContent.Trim()).IsEqualTo("Save");
    }

    [Test]
    public async Task Can_have_an_icon_that_adds_nothing_to_its_name()
    {
        using var context = new BunitContext();

        var button = context.Render<Button>(parameters => parameters.Add(p => p.Icon, IconName.Trash).AddChildContent("Delete"));

        await Assert.That(button.Find("svg").GetAttribute("aria-hidden")).IsEqualTo("true");
        await Assert.That(button.Find("button").TextContent.Trim()).IsEqualTo("Delete");
    }

    [Test]
    public async Task An_icon_button_is_named_by_its_label_which_is_also_its_tooltip()
    {
        using var context = new BunitContext();

        var button = context.Render<IconButton>(parameters => parameters.Add(p => p.Icon, IconName.Clock).Add(p => p.Label, "Snooze Call the bank")).Find("button");

        await Assert.That(button.GetAttribute("aria-label")).IsEqualTo("Snooze Call the bank");
        await Assert.That(button.GetAttribute("title")).IsEqualTo("Snooze Call the bank");
        await Assert.That(button.GetAttribute("type")).IsEqualTo("button");
    }

    [Test]
    public async Task An_icon_button_can_have_a_shorter_tooltip()
    {
        using var context = new BunitContext();

        var button = context.Render<IconButton>(parameters => parameters
            .Add(p => p.Icon, IconName.Clock).Add(p => p.Label, "Snooze Call the bank").Add(p => p.Tooltip, "Snooze")).Find("button");

        await Assert.That(button.GetAttribute("title")).IsEqualTo("Snooze");
    }
}
