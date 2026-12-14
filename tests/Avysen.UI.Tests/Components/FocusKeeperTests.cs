using Avysen.UI.Components;
using Bunit;

namespace Avysen.UI.Tests.Components;

public class FocusKeeperTests
{
    [Test]
    public async Task It_wraps_its_content_and_tells_the_script_which_rows_to_keep_focus_in()
    {
        using var context = new AppTestContext();

        var keeper = context.Render<FocusKeeper>(parameters => parameters
            .Add(p => p.Rows, ".row").Add(p => p.Target, "a").Add(p => p.Fallback, ".heading a").AddChildContent("<div class=\"row\"><a href=\"x\">X</a></div>"));

        await Assert.That(keeper.Find(".focus-keeper .row a").TextContent).IsEqualTo("X");
        var watch = context.FocusKeeperModule.Invocations["watch"].Single();
        await Assert.That(watch.Arguments.Skip(1).Select(argument => argument?.ToString() ?? "").ToList()).IsEquivalentTo([".row", "a", ".heading a"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task It_stops_watching_when_it_goes()
    {
        using var context = new AppTestContext();
        var keeper = context.Render<FocusKeeper>(parameters => parameters.Add(p => p.Rows, ".row").Add(p => p.Target, "a"));

        await keeper.Instance.DisposeAsync();

        await Assert.That(context.FocusKeeperModule.Invocations["unwatch"]).Count().IsEqualTo(1);
    }
}
