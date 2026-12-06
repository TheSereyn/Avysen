using Avysen.UI.Components;
using Bunit;

namespace Avysen.UI.Tests.Components;

public class CompletionRingTests
{
    [Test]
    public async Task Is_a_named_checkbox_that_shows_whether_its_done()
    {
        using var context = new BunitContext();

        var open = Render(context, done: false).Find("input[type=checkbox]");
        var done = Render(context, done: true).Find("input[type=checkbox]");

        await Assert.That(open.GetAttribute("aria-label")).IsEqualTo("Done: Call the bank");
        await Assert.That(open.HasAttribute("checked")).IsFalse();
        await Assert.That(done.HasAttribute("checked")).IsTrue();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task A_click_asks_for_the_other_state_and_changes_nothing_itself(bool done)
    {
        using var context = new BunitContext();
        bool? asked = null;
        var ring = Render(context, done, value => asked = value);

        ring.Find("input").Click();

        await Assert.That(asked).IsEqualTo(!done);
        await Assert.That(ring.Find("input").HasAttribute("checked")).IsEqualTo(done);
        await Assert.That(ring.Find("input").HasAttribute("blazor:onclick:preventdefault")).IsTrue();
    }

    [Test]
    public async Task Can_be_small_or_disabled()
    {
        using var context = new BunitContext();

        var ring = context.Render<CompletionRing>(parameters => parameters.Add(p => p.Checked, false).Add(p => p.Label, "Done: Call the bank")
            .Add(p => p.Small, true).AddUnmatched("disabled", true)).Find("input");

        await Assert.That(ring.ClassName).IsEqualTo("ring small");
        await Assert.That(ring.HasAttribute("disabled")).IsTrue();
    }

    private static IRenderedComponent<CompletionRing> Render(BunitContext context, bool done, Action<bool>? onChange = null) =>
        context.Render<CompletionRing>(parameters => parameters.Add(p => p.Checked, done).Add(p => p.Label, "Done: Call the bank").Add(p => p.OnChange, value => onChange?.Invoke(value)));
}
